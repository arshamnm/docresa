using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Docresa.Api.Controllers;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Docresa.IntegrationTests;

public sealed class DatasetImportLifecycleTests
{
    [Fact]
    public async Task Csv_import_inspects_parses_preserves_text_and_commits_idempotently()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"dataset-import-{Guid.NewGuid():N}@example.test";
        using (var register = await SendJsonAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(register.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendJsonAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        const string csv = "id,name\r\n00017,\"سارا\r\nمحمدی\"\r\n";
        using var uploadRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/dataset-imports?fileName=recipients.csv")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(csv))
        };
        uploadRequest.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        uploadRequest.Headers.Add("Origin", "https://docresa.example");
        uploadRequest.Headers.Add("X-CSRF-TOKEN", csrf);
        using var upload = await client.SendAsync(uploadRequest);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var imported = await upload.Content.ReadFromJsonAsync<DatasetImportResponse>();
        Assert.NotNull(imported);
        Assert.Equal("inspected", imported.State);

        using var parse = await SendJsonAsync(client, $"/api/v1/dataset-imports/{imported.Id}/parse",
            new ParseDatasetImportRequest(imported.Version), csrf);
        Assert.Equal(HttpStatusCode.OK, parse.StatusCode);
        var parsed = await parse.Content.ReadFromJsonAsync<DatasetImportResponse>();
        Assert.NotNull(parsed);
        using var previewResponse = await client.GetAsync($"/api/v1/dataset-imports/{imported.Id}/preview");
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        using var preview = JsonDocument.Parse(await previewResponse.Content.ReadAsStringAsync());
        Assert.Equal("00017", preview.RootElement.GetProperty("rows")[0][0].GetString());
        Assert.Equal("سارا\nمحمدی", preview.RootElement.GetProperty("rows")[0][1].GetString());

        var commitRequest = new CommitDatasetImportRequest(parsed.Version, "دریافت‌کنندگان", Data: preview.RootElement.Clone());
        using var commit = await SendJsonAsync(client, $"/api/v1/dataset-imports/{imported.Id}/commit", commitRequest, csrf);
        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
        var result = await commit.Content.ReadFromJsonAsync<DatasetImportCommitResponse>();
        Assert.NotNull(result);
        using var retry = await SendJsonAsync(client, $"/api/v1/dataset-imports/{imported.Id}/commit", commitRequest, csrf);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(result.DatasetId, (await retry.Content.ReadFromJsonAsync<DatasetImportCommitResponse>())?.DatasetId);

        using var ambiguousUploadRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/dataset-imports?fileName=ambiguous.csv")
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes("a,b;c\n1,2;3\n"))
        };
        ambiguousUploadRequest.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        ambiguousUploadRequest.Headers.Add("Origin", "https://docresa.example");
        ambiguousUploadRequest.Headers.Add("X-CSRF-TOKEN", csrf);
        using var ambiguousUpload = await client.SendAsync(ambiguousUploadRequest);
        Assert.Equal(HttpStatusCode.Created, ambiguousUpload.StatusCode);
        var ambiguous = await ambiguousUpload.Content.ReadFromJsonAsync<DatasetImportResponse>();
        Assert.NotNull(ambiguous);
        Assert.Contains("delimiter_ambiguous", ambiguous.Report.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("code").GetString()));
        using var selectedParse = await SendJsonAsync(client, $"/api/v1/dataset-imports/{ambiguous.Id}/parse",
            new ParseDatasetImportRequest(ambiguous.Version, Delimiter: ";"), csrf);
        Assert.Equal(HttpStatusCode.OK, selectedParse.StatusCode);
        using var selectedPreview = JsonDocument.Parse(await (await client.GetAsync($"/api/v1/dataset-imports/{ambiguous.Id}/preview")).Content.ReadAsStringAsync());
        Assert.Equal("a,b", selectedPreview.RootElement.GetProperty("columns")[0].GetProperty("header").GetString());
        Assert.Equal("3", selectedPreview.RootElement.GetProperty("rows")[0][1].GetString());

        using var invalidUtf8Request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/dataset-imports?fileName=invalid.csv")
        {
            Content = new ByteArrayContent([0xC3, 0x28])
        };
        invalidUtf8Request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        invalidUtf8Request.Headers.Add("Origin", "https://docresa.example");
        invalidUtf8Request.Headers.Add("X-CSRF-TOKEN", csrf);
        using var invalidUtf8 = await client.SendAsync(invalidUtf8Request);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalidUtf8.StatusCode);
        Assert.Contains("invalid_utf8", await invalidUtf8.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Xlsx_import_requires_worksheet_choice_preserves_strings_formats_simple_numbers_and_blocks_formulas()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"xlsx-dataset-{Guid.NewGuid():N}@example.test";
        using (var register = await SendJsonAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(register.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendJsonAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        async Task<(HttpStatusCode Status, DatasetImportResponse? Body)> Upload(byte[] bytes, string fileName)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/dataset-imports?fileName={fileName}") { Content = new ByteArrayContent(bytes) };
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
            request.Headers.Add("Origin", "https://docresa.example"); request.Headers.Add("X-CSRF-TOKEN", csrf);
            using var response = await client.SendAsync(request);
            return (response.StatusCode, response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<DatasetImportResponse>() : null);
        }

        var workbookBytes = BuildXlsx(false);
        using (var fixtureStream = new MemoryStream(workbookBytes))
        using (var fixture = SpreadsheetDocument.Open(fixtureStream, false))
        using (var reader = OpenXmlReader.Create(fixture.WorkbookPart!.WorksheetParts.First()))
        {
            var rowCellCounts = new List<int>();
            while (reader.Read()) if (reader.ElementType == typeof(Row)) rowCellCounts.Add((reader.LoadCurrentElement() as Row)?.Elements<Cell>().Count() ?? -1);
            Assert.Equal(new[] { 5, 5 }, rowCellCounts);
        }
        var uploaded = await Upload(workbookBytes, "workbook.xlsx");
        Assert.Equal(HttpStatusCode.Created, uploaded.Status);
        var import = Assert.IsType<DatasetImportResponse>(uploaded.Body);
        Assert.Equal(2, import.Worksheets.GetArrayLength());
        Assert.True(import.Worksheets.EnumerateArray().Any(sheet => sheet.GetProperty("hidden").GetBoolean()), import.Worksheets.ToString());
        using var parsed = await SendJsonAsync(client, $"/api/v1/dataset-imports/{import.Id}/parse",
            new ParseDatasetImportRequest(import.Version, WorksheetName: "Data"), csrf);
        Assert.Equal(HttpStatusCode.OK, parsed.StatusCode);
        var parseResult = Assert.IsType<DatasetImportResponse>(await parsed.Content.ReadFromJsonAsync<DatasetImportResponse>());
        using var previewResponse = await client.GetAsync($"/api/v1/dataset-imports/{import.Id}/preview");
        using var preview = JsonDocument.Parse(await previewResponse.Content.ReadAsStringAsync());
        var parsedRows = preview.RootElement.GetProperty("rows");
        Assert.True(parsedRows.GetArrayLength() > 0, preview.RootElement.ToString());
        var row = parsedRows[0];
        Assert.Equal("00017", row[0].GetString());
        Assert.Equal("00123", row[1].GetString());
        Assert.Equal("125000", row[2].GetString());
        Assert.Equal("TRUE", row[3].GetString());
        Assert.Contains("numeric_format_raw_value", parseResult.Report.GetProperty("entries").EnumerateArray().Select(entry => entry.GetProperty("code").GetString()));

        var formulaUpload = await Upload(BuildXlsx(true), "formula.xlsx");
        Assert.Equal(HttpStatusCode.Created, formulaUpload.Status);
        var formulaImport = Assert.IsType<DatasetImportResponse>(formulaUpload.Body);
        using var formulaParse = await SendJsonAsync(client, $"/api/v1/dataset-imports/{formulaImport.Id}/parse",
            new ParseDatasetImportRequest(formulaImport.Version, WorksheetName: "Data"), csrf);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, formulaParse.StatusCode);
        Assert.Contains("formula_not_supported", await formulaParse.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static byte[] BuildXlsx(bool includeFormula)
    {
        using var output = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(output, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Workbook();
            var stylesPart = workbookPart.AddNewPart<WorkbookStylesPart>();
            stylesPart.Stylesheet = new Stylesheet(
                new NumberingFormats(new NumberingFormat { NumberFormatId = 164, FormatCode = "00000" }) { Count = 1 },
                new CellFormats(new CellFormat(), new CellFormat { NumberFormatId = 164, ApplyNumberFormat = true },
                    new CellFormat { NumberFormatId = 14, ApplyNumberFormat = true }) { Count = 3 });
            stylesPart.Stylesheet.Save();
            var visible = AddWorksheet(workbookPart, "Data", SheetStateValues.Visible, includeFormula);
            var hidden = AddWorksheet(workbookPart, "Hidden", SheetStateValues.Hidden, false);
            workbookPart.Workbook.AppendChild(new Sheets(
                new Sheet { Id = workbookPart.GetIdOfPart(visible), SheetId = 1, Name = "Data" },
                new Sheet { Id = workbookPart.GetIdOfPart(hidden), SheetId = 2, Name = "Hidden", State = SheetStateValues.Hidden }));
            workbookPart.Workbook.Save();
        }
        return output.ToArray();

        static WorksheetPart AddWorksheet(WorkbookPart workbook, string name, SheetStateValues state, bool formula)
        {
            _ = name; _ = state;
            var part = workbook.AddNewPart<WorksheetPart>();
            var first = new Row { RowIndex = 1 };
            first.Append(Inline("A1", "شناسه"), Inline("B1", "شمارهٔ نمایشی"), Inline("C1", "مقدار"), Inline("D1", "تأیید"), Inline("E1", "تاریخ"));
            var data = new Row { RowIndex = 2 };
            data.Append(Inline("A2", "00017"),
                new Cell { CellReference = "B2", DataType = CellValues.Number, CellValue = new CellValue("123"), StyleIndex = 1 },
                new Cell { CellReference = "C2", DataType = CellValues.Number, CellValue = new CellValue("1.25E5") },
                new Cell { CellReference = "D2", DataType = CellValues.Boolean, CellValue = new CellValue("1") },
                new Cell { CellReference = "E2", DataType = CellValues.Number, CellValue = new CellValue("45200"), StyleIndex = 2 });
            if (formula) data.Append(new Cell { CellReference = "F2", CellFormula = new CellFormula("1+1"), CellValue = new CellValue("2") });
            part.Worksheet = new Worksheet(new SheetData(first, data));
            part.Worksheet.Save();
            return part;
        }
        static Cell Inline(string reference, string value) => new() { CellReference = reference, DataType = CellValues.InlineString, InlineString = new InlineString(new Text(value)) };
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        var csrf = await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>();
        Assert.NotNull(csrf);
        return csrf.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendJsonAsync<T>(HttpClient client, string path, T value, string csrf)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(value) };
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        return await client.SendAsync(request);
    }
}

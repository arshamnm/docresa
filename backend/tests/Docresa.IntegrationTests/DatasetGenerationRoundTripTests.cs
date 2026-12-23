using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Docresa.Api.Controllers;
using Docresa.Api.Infrastructure;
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

public sealed class DatasetGenerationRoundTripTests
{
    [Fact]
    public async Task Csv_and_xlsx_templates_round_trip_into_two_datasets_for_one_saved_design()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IExceptionHandler>();
                services.AddSingleton<IExceptionHandler, TestExceptionHandler>();
            }));
        using var client = factory.CreateClient();
        var csrf = await BootstrapAsync(client);
        var email = $"dataset-round-trip-{Guid.NewGuid():N}@example.test";
        using (var register = await SendJsonAsync(client, "/auth/register", new RegisterRequest(email, "InitialPassword123", "آزمایش", "/workspace"), csrf))
            Assert.True(register.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK, await register.Content.ReadAsStringAsync());
        csrf = await BootstrapAsync(client);
        using (var login = await SendJsonAsync(client, "/auth/login", new LoginRequest(email, "InitialPassword123", "/workspace"), csrf))
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        csrf = await BootstrapAsync(client);

        using var createDocument = await SendJsonAsync(client, "/api/v1/documents", new CreateDocumentRequest("طرح دو مجموعه‌داده", 120, 80, "#ffffff"), csrf);
        var document = await createDocument.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.Equal(HttpStatusCode.Created, createDocument.StatusCode);
        Assert.NotNull(document);
        var idVariable = Guid.NewGuid();
        var nameVariable = Guid.NewGuid();
        using var design = JsonDocument.Parse(Design(idVariable, nameVariable));
        using var saveDocument = await SendJsonAsync(client, $"/api/v1/documents/{document.Id}/revisions",
            new SaveDocumentRevisionRequest(Guid.NewGuid(), design.RootElement), csrf, document.ETag);
        var savedDocument = await saveDocument.Content.ReadFromJsonAsync<DocumentSaveResponse>();
        Assert.Equal(HttpStatusCode.OK, saveDocument.StatusCode);
        Assert.NotNull(savedDocument);

        using var csvTemplateResponse = await client.GetAsync($"/api/v1/documents/{document.Id}/data-template?revisionId={savedDocument.RevisionId}&format=csv");
        Assert.Equal(HttpStatusCode.OK, csvTemplateResponse.StatusCode);
        var csvTemplate = Encoding.UTF8.GetString(await csvTemplateResponse.Content.ReadAsByteArrayAsync());
        Assert.Contains("\"id\",\"name\"", csvTemplate, StringComparison.Ordinal);
        var csv = csvTemplate.TrimEnd('\r', '\n') + "\r\n\"00017\",\"سارا\r\nمحمدی\"\r\n";
        var csvImport = await UploadAsync(client, "from-template.csv", Encoding.UTF8.GetBytes(csv), csrf);
        using var csvParse = await SendJsonAsync(client, $"/api/v1/dataset-imports/{csvImport.Id}/parse", new ParseDatasetImportRequest(csvImport.Version), csrf);
        var parsedCsv = await csvParse.Content.ReadFromJsonAsync<DatasetImportResponse>();
        Assert.Equal(HttpStatusCode.OK, csvParse.StatusCode);
        Assert.NotNull(parsedCsv);
        using var csvPreview = await client.GetAsync($"/api/v1/dataset-imports/{csvImport.Id}/preview");
        using var csvDraft = JsonDocument.Parse(await csvPreview.Content.ReadAsStringAsync());
        Assert.Equal("00017", csvDraft.RootElement.GetProperty("rows")[0][0].GetString());
        Assert.Equal("سارا\nمحمدی", csvDraft.RootElement.GetProperty("rows")[0][1].GetString());
        var correctedCsv = JsonNode.Parse(csvDraft.RootElement.GetRawText())!.AsObject();
        correctedCsv["rows"]!.AsArray()[0]!.AsArray()[1] = "سارا\nمحمدی اصلاح‌شده";
        using var correctedCsvJson = JsonDocument.Parse(correctedCsv.ToJsonString());
        using var csvCommit = await SendJsonAsync(client, $"/api/v1/dataset-imports/{csvImport.Id}/commit",
            new CommitDatasetImportRequest(parsedCsv.Version, Name: "دادهٔ CSV", ClientSaveId: Guid.NewGuid(), Data: correctedCsvJson.RootElement), csrf);
        var csvResult = await csvCommit.Content.ReadFromJsonAsync<DatasetImportCommitResponse>();
        Assert.Equal(HttpStatusCode.OK, csvCommit.StatusCode);
        Assert.NotNull(csvResult);

        using var xlsxTemplateResponse = await client.GetAsync($"/api/v1/documents/{document.Id}/data-template?revisionId={savedDocument.RevisionId}&format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsxTemplateResponse.StatusCode);
        var xlsxTemplate = AddRow(await xlsxTemplateResponse.Content.ReadAsByteArrayAsync(), "00018", "مریم");
        var xlsxImport = await UploadAsync(client, "from-template.xlsx", xlsxTemplate, csrf);
        Assert.Equal("Data", xlsxImport.Worksheets[0].GetProperty("name").GetString());
        using var xlsxParse = await SendJsonAsync(client, $"/api/v1/dataset-imports/{xlsxImport.Id}/parse",
            new ParseDatasetImportRequest(xlsxImport.Version, WorksheetName: "Data"), csrf);
        var parsedXlsx = await xlsxParse.Content.ReadFromJsonAsync<DatasetImportResponse>();
        Assert.True(xlsxParse.IsSuccessStatusCode, await xlsxParse.Content.ReadAsStringAsync());
        Assert.NotNull(parsedXlsx);
        using var xlsxPreview = await client.GetAsync($"/api/v1/dataset-imports/{xlsxImport.Id}/preview");
        using var xlsxDraft = JsonDocument.Parse(await xlsxPreview.Content.ReadAsStringAsync());
        Assert.Equal("00018", xlsxDraft.RootElement.GetProperty("rows")[0][0].GetString());
        using var xlsxCommit = await SendJsonAsync(client, $"/api/v1/dataset-imports/{xlsxImport.Id}/commit",
            new CommitDatasetImportRequest(parsedXlsx.Version, Name: "دادهٔ XLSX", ClientSaveId: Guid.NewGuid(), Data: xlsxDraft.RootElement), csrf);
        var xlsxResult = await xlsxCommit.Content.ReadFromJsonAsync<DatasetImportCommitResponse>();
        Assert.Equal(HttpStatusCode.OK, xlsxCommit.StatusCode);
        Assert.NotNull(xlsxResult);

        var csvTable = csvDraft.RootElement;
        var xlsxTable = xlsxDraft.RootElement;
        var csvColumns = csvTable.GetProperty("columns");
        var xlsxColumns = xlsxTable.GetProperty("columns");
        Assert.NotEqual(csvColumns[0].GetProperty("id").GetString(), xlsxColumns[0].GetProperty("id").GetString());
        async Task ValidateDataset(Guid revisionId, JsonElement columns)
        {
            var request = new GenerationRequestV1(savedDocument.RevisionId, revisionId,
                new RowSelectionV1("all"),
                [new(idVariable, "column", columns[0].GetProperty("id").GetGuid()), new(nameVariable, "column", columns[1].GetProperty("id").GetGuid())],
                new GenerationOutputV1("pdf", null, null, null), []);
            using var response = await SendJsonAsync(client, "/api/v1/generation/validate", request, csrf);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var validation = await response.Content.ReadFromJsonAsync<GenerationValidationResponse>();
            Assert.True(validation?.CanGenerate, await response.Content.ReadAsStringAsync());
            Assert.Equal(1, validation?.ValidRows);
        }
        await ValidateDataset(csvResult.RevisionId, csvColumns);
        await ValidateDataset(xlsxResult.RevisionId, xlsxColumns);
    }

    private static string Design(Guid idVariable, Guid nameVariable) => JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        page = new { width = 120, height = 80, unit = "mm", background = new { kind = "color", color = "#ffffff" } },
        elements = new[] { new
        {
            kind = "text", id = Guid.NewGuid(), name = "گیرنده", visible = true, locked = false, opacity = 1,
            width = 300, height = 48, transform = new[] { 1, 0, 0, 1, 10, 10 },
            segments = new object[] { new { kind = "variable", variableId = idVariable }, new { kind = "literal", text = " · " }, new { kind = "variable", variableId = nameVariable } },
            fontId = "vazirmatn", fontSize = 20, fontWeight = 400, color = "#102f38", alignment = "start", direction = "rtl", lineHeight = 1.2, wrap = "word", overflow = "error"
        } },
        variables = new[] { new { id = idVariable, key = "id", label = "شناسه", required = true, defaultValue = (string?)null }, new { id = nameVariable, key = "name", label = "نام", required = true, defaultValue = (string?)null } },
        guides = Array.Empty<object>()
    });

    private static byte[] AddRow(byte[] source, string id, string name)
    {
        using var stream = new MemoryStream();
        stream.Write(source);
        stream.Position = 0;
        using (var book = SpreadsheetDocument.Open(stream, true))
        {
            var sheet = book.WorkbookPart!.WorksheetParts.Single();
            var data = sheet.Worksheet.GetFirstChild<SheetData>()!;
            var row = new Row { RowIndex = 2 };
            row.Append(Inline("A2", id), Inline("B2", name));
            data.Append(row);
            sheet.Worksheet.Save();
            book.WorkbookPart.Workbook.Save();
        }
        return stream.ToArray();
    }

    private static Cell Inline(string address, string value) => new()
    {
        CellReference = address, DataType = CellValues.InlineString, InlineString = new InlineString(new Text(value))
    };

    private static async Task<DatasetImportResponse> UploadAsync(HttpClient client, string fileName, byte[] content, string csrf)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/dataset-imports?fileName={Uri.EscapeDataString(fileName)}")
        { Content = new ByteArrayContent(content) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DatasetImportResponse>())!;
    }

    private static async Task<string> BootstrapAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/auth/csrf");
        return (await response.Content.ReadFromJsonAsync<CsrfBootstrapResponse>())!.RequestToken;
    }

    private static async Task<HttpResponseMessage> SendJsonAsync<T>(HttpClient client, string path, T value, string csrf, string? etag = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(value) };
        request.Headers.Add("Origin", "https://docresa.example");
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match", etag);
        return await client.SendAsync(request);
    }
}

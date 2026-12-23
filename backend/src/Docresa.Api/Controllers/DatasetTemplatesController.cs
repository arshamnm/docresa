using System.Net.Mime;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Docresa.Api.Infrastructure;
using Docresa.Infrastructure.Persistence;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Docresa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/documents/{id:guid}/data-template")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DatasetTemplatesController(DocresaDbContext database) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Download(Guid id, [FromQuery] Guid? revisionId = null, [FromQuery] string format = "csv")
    {
        if (format is not ("csv" or "xlsx"))
            throw new DocresaApiException(StatusCodes.Status400BadRequest, "invalid_template_format", "قالب انتخاب‌شده پشتیبانی نمی‌شود.");
        var ownerId = CurrentOwnerId();
        var document = await database.Documents.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == ownerId && row.Id == id && row.DeletedAt == null, HttpContext.RequestAborted);
        if (document is null) return NotFound();
        var selectedRevisionId = revisionId ?? document.CurrentRevisionId;
        var revision = await database.DocumentRevisions.AsNoTracking().SingleOrDefaultAsync(
            row => row.OwnerId == ownerId && row.DocumentId == id && row.Id == selectedRevisionId, HttpContext.RequestAborted);
        if (revision is null) return NotFound();
        using var design = JsonDocument.Parse(revision.DesignJson);
        var keys = design.RootElement.GetProperty("variables").EnumerateArray()
            .Select(row => row.GetProperty("key").GetString() ?? string.Empty).ToArray();
        if (keys.Length == 0)
            throw new DocresaApiException(StatusCodes.Status409Conflict, "no_template_variables", "این سند متغیر تعریف‌شده‌ای ندارد؛ مجموعه‌داده را مستقیم بسازید.");
        var safeTitle = string.Concat(document.Title.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
        if (format == "csv")
        {
            var csv = new StringBuilder("\uFEFF");
            csv.AppendLine(string.Join(',', keys.Select(EscapeCsv)));
            return File(new UTF8Encoding(false).GetBytes(csv.ToString()), "text/csv; charset=utf-8", $"{safeTitle}-dataset-template.csv");
        }
        return File(CreateXlsx(keys), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{safeTitle}-dataset-template.xlsx");
    }

    private Guid CurrentOwnerId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id : throw new DocresaApiException(StatusCodes.Status401Unauthorized, "unauthorized", "برای انجام این درخواست وارد شوید.");

    private static string EscapeCsv(string value)
    {
        if (value.Length > 0 && (value.TrimStart().StartsWith('=') || value.TrimStart().StartsWith('+')
            || value.TrimStart().StartsWith('-') || value.TrimStart().StartsWith('@') || value[0] < ' ')) value = "'" + value;
        return '"' + value.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
    }

    private static byte[] CreateXlsx(IReadOnlyList<string> headers)
    {
        using var output = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(output, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new Workbook();
            var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
            var sheetData = new SheetData();
            worksheetPart.Worksheet = new Worksheet(sheetData);
            var headerRow = new Row { RowIndex = 1 };
            for (var index = 0; index < headers.Count; index++)
            {
                var columnNumber = index + 1;
                var columnName = string.Empty;
                while (columnNumber > 0)
                {
                    columnNumber--;
                    columnName = (char)('A' + columnNumber % 26) + columnName;
                    columnNumber /= 26;
                }
                headerRow.Append(new Cell
                {
                    CellReference = $"{columnName}1", DataType = CellValues.InlineString,
                    InlineString = new InlineString(new Text(headers[index]))
                });
            }
            sheetData.Append(headerRow);
            var sheets = workbookPart.Workbook.AppendChild(new Sheets());
            sheets.Append(new Sheet { Id = workbookPart.GetIdOfPart(worksheetPart), SheetId = 1, Name = "Data" });
            workbookPart.Workbook.Save();
        }
        return output.ToArray();
    }
}

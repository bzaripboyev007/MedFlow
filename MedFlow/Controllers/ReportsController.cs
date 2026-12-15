using ClosedXML.Excel;
using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.ReportServices;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

/// <summary>
/// Admin hisobotlari: GET /Reports/Get?name=revenue&amp;from=2026-12-01&amp;to=2026-12-31&amp;format=json|xlsx.
/// name: revenue, nurses, medicine-movement, top-medicines, debtors, missed.
/// </summary>
[ApiController]
[Route("[controller]/[action]")]
[Authorize(Roles = RoleGroups.Admin)]
public class ReportsController : ApiControllerBase
{
    private readonly IReportService _reports;

    public ReportsController(IReportService reports) => _reports = reports;

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string name, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] string format = "json", CancellationToken ct = default)
    {
        var today = ClinicClock.Today;
        var f = from ?? new DateOnly(today.Year, today.Month, 1);
        var t = to ?? today;
        if (t < f)
        {
            ModelState.AddModelError("to", "Tugash sanasi boshlanish sanasidan oldin bo'lmasligi kerak.");
            return ValidationProblem(ModelState);
        }
        if (t.DayNumber - f.DayNumber > 366)
        {
            ModelState.AddModelError("to", "Davr 1 yildan oshmasligi kerak.");
            return ValidationProblem(ModelState);
        }

        var table = await _reports.BuildAsync(name ?? "", f, t, ct);
        if (table is null) return NotFound(new { title = "Bunday hisobot yo'q." });

        if (!string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase)) return Ok(table);

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(table.Name.Length > 31 ? table.Name[..31] : table.Name);
        ws.Cell(1, 1).Value = $"{table.Title}  ({f:dd.MM.yyyy} – {t:dd.MM.yyyy})";
        ws.Cell(1, 1).Style.Font.Bold = true;
        for (var c = 0; c < table.Columns.Count; c++)
        {
            var cell = ws.Cell(3, c + 1);
            cell.Value = table.Columns[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        var row = 4;
        foreach (var r in table.Rows.Concat(table.Totals is null ? Array.Empty<List<object?>>() : new[] { table.Totals }))
        {
            for (var c = 0; c < r.Count; c++) SetCell(ws.Cell(row, c + 1), r[c]);
            if (ReferenceEquals(r, table.Totals)) ws.Row(row).Style.Font.Bold = true;
            row++;
        }
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"{table.Name}_{f:yyyyMMdd}_{t:yyyyMMdd}.xlsx");
    }

    private static void SetCell(IXLCell cell, object? v)
    {
        switch (v)
        {
            case null: break;
            case decimal d: cell.Value = d; cell.Style.NumberFormat.Format = "#,##0.##"; break;
            case int i: cell.Value = i; break;
            case long l: cell.Value = l; break;
            case double db: cell.Value = db; break;
            default: cell.Value = v.ToString(); break;
        }
    }
}

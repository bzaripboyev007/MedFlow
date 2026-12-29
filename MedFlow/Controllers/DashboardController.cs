using MedFlow.Application.MedFlowServis.DashboardServices;
using MedFlow.Application.MedFlowServis.DashboardServices.Concrete;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
[Authorize(Roles = RoleGroups.Admin)]
public class DashboardController : ApiControllerBase
{
    private readonly IDashboardService _dashboard;

    public DashboardController(IDashboardService dashboard)
    {
        _dashboard = dashboard;
    }

    /// <summary>Admin paneli kartalaridagi sonlar. Sana "yyyy-MM-dd"; berilmasa - bugun.</summary>
    [HttpGet]
    public async Task<ActionResult<DashboardSummaryDto>> Summary([FromQuery] string? date, CancellationToken ct)
    {
        var result = await _dashboard.GetSummaryAsync(date, ct);
        return FromStatus(result, _dashboard);
    }

    /// <summary>Haftalik grafik: dushanbadan yakshanbagacha har kungi bronlar soni (bekor qilinganlarsiz).
    /// Sana berilsa - shu sana tushgan hafta, berilmasa - joriy hafta.</summary>
    [HttpGet]
    public async Task<ActionResult<List<WeeklyStatDto>>> WeeklyStats([FromQuery] string? date, CancellationToken ct)
    {
        var result = await _dashboard.GetWeeklyStatsAsync(date, ct);
        return FromStatus(result, _dashboard);
    }

    /// <summary>Bosh sahifa: kartalar, chiziqlar, bemorlar oqimi, bugungi jadval, so'nggi buyurtmalar, bildirishnomalar.</summary>
    [HttpGet]
    public async Task<ActionResult<DashboardOverviewDto>> Overview(CancellationToken ct)
        => Ok(await _dashboard.GetOverviewAsync(ct));

    /// <summary>Tashriflar grafigi: period = week | month | year, date - davr ichidagi istalgan kun (berilmasa - bugun).</summary>
    [HttpGet]
    public async Task<ActionResult<VisitStatsDto>> VisitStats([FromQuery] string? period, [FromQuery] string? date, CancellationToken ct)
    {
        var result = await _dashboard.GetVisitStatsAsync(period, date, ct);
        return FromStatus(result, _dashboard);
    }
}

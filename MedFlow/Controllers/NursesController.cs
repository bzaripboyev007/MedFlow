using MedFlow.Application.Common;
using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.Auth;
using MedFlow.Extensions;
using MedFlow.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
public class NursesController : ApiControllerBase
{
    private readonly INurseService _nurses;
    private readonly INurseAvailabilityService _availability;

    public NursesController(INurseService nurses, INurseAvailabilityService availability)
    {
        _nurses = nurses;
        _availability = availability;
    }

    [HttpPost]
    [Authorize(Policy = PermissionCode.NurseCreate)]
    public async Task<ActionResult<NurseDto>> Create([FromBody] CreateNurseRequest request, CancellationToken ct)
    {
        var result = await _nurses.CreateAsync(request, ct);
        if (!_nurses.IsValid)
        {
            return FromStatus(result, _nurses);
        }

        return CreatedAtAction(nameof(GetById), new { id = result!.Id }, result);
    }

    // Hamshiraning to'liq ma'lumoti (telefon, narx, reyting): Admin - hammasi, hamshira - faqat o'zi.
    // Bemor va mehmon PublicList dan foydalanadi.
    [HttpGet("{id:int}")]
    [Authorize(Roles = RoleGroups.Staff)]
    public async Task<ActionResult<NurseDto>> GetById(int id, CancellationToken ct)
    {
        if (!User.IsInRole("Admin") && User.GetLinkedNurseId() != id)
        {
            return Forbid();
        }

        var result = await _nurses.GetByIdAsync(id, ct);
        return FromStatus(result, _nurses);
    }

    // Barcha hamshiralarning shaxsiy ma'lumoti - faqat Admin (hamshira boshqalarning telefonini ko'rmasin).
    [HttpGet]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<List<NurseDto>>> List([FromQuery] NurseType? type, [FromQuery] Gender? gender, CancellationToken ct)
    {
        var result = await _nurses.ListAsync(type, gender, ct);
        return FromStatus(result, _nurses);
    }

    /// <summary>Bron sahifasi uchun faol hamshiralar (mehmon ham ko'ra oladi, telefon raqamisiz).</summary>
    [HttpGet]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<ActionResult<List<PublicNurseDto>>> PublicList([FromQuery] NurseType? type, [FromQuery] Gender? gender, CancellationToken ct)
    {
        var result = await _nurses.ListPublicAsync(type, gender, ct);
        return FromStatus(result, _nurses);
    }

    /// <summary>
    /// Admin "Hamshira Panel"i: barcha faol hamshiralarning shu kundagi ishi -
    /// qancha bemor qabul qildi, qancha vaqt ishladi. date bo'lmasa - bugun (klinika vaqti).
    /// </summary>
    [HttpGet]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<List<NurseTodayStatDto>>> DayStats([FromQuery] DateOnly? date, CancellationToken ct)
    {
        var result = await _nurses.GetDayStatsAsync(date ?? ClinicClock.Today, ct);
        return FromStatus(result, _nurses);
    }

    /// <summary>Barcha hamshiralar (F.I.O. bo'yicha alifbo tartibida, ishdan bo'shaganlar ham). Faqat Admin.</summary>
    [HttpGet]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<List<NurseDto>>> GetList(CancellationToken ct)
    {
        var result = await _nurses.ListAsync(null, null, ct);
        return FromStatus(result, _nurses);
    }

    /// <summary>Hamshiralar ro'yxati: F.I.O. qidiruvi, toifa/jins/holat filtri, saralash va sahifalash. Faqat Admin.</summary>
    [HttpPost]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<PagedResultDto<NurseDto>>> SortFilter([FromBody] NurseSortFilterRequest request, CancellationToken ct)
    {
        var result = await _nurses.SortFilterAsync(request, ct);
        return FromStatus(result, _nurses);
    }

    /// <summary>Admin hamshira parolini almashtiradi; hamshiraning eski sessiyalari yopiladi.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<IActionResult> ChangePassword(int id, [FromBody] ChangeNursePasswordRequest request, CancellationToken ct)
    {
        await _nurses.ChangePasswordAsync(id, request.NewPassword, ct);
        if (!_nurses.IsValid)
        {
            _nurses.CopyErrorsToModelState(ModelState);
            return ValidationProblem(ModelState);
        }

        return NoContent();
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = PermissionCode.NurseEdit)]
    public async Task<ActionResult<NurseDto>> Update(int id, [FromBody] UpdateNurseRequest request, CancellationToken ct)
    {
        var result = await _nurses.UpdateAsync(id, request, ct);
        return FromStatus(result, _nurses);
    }

    /// <summary>Hamshiraning bir kunda band vaqtlari (seanslar + faol bronlar). "availability" aniq route,
    /// shuning uchun GetById bilan to'qnashmaydi.</summary>
    [HttpGet("availability/{id:int}")]
    [Authorize(Policy = PermissionCode.BookingView)]
    public async Task<ActionResult<List<BusySlotDto>>> GetAvailability(int id, [FromQuery] DateTime date, CancellationToken ct)
    {
        var result = await _nurses.GetAvailabilityAsync(id, date, ct);
        return FromStatus(result, _nurses);
    }

    // --- Ish jadvali va ta'til (2.2) ---

    [HttpGet("{id:int}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<NurseScheduleResultDto>> Schedule(int id, CancellationToken ct)
    {
        var result = await _nurses.GetScheduleAsync(id, ct);
        return FromStatus(result, _nurses);
    }

    /// <summary>Haftalik jadvalni to'liq almashtirish. Bo'sh "days" - jadval olib tashlanadi (cheklovsiz).</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<NurseScheduleResultDto>> SetSchedule(int id, [FromBody] SetNurseScheduleRequest request, CancellationToken ct)
    {
        var result = await _nurses.SetScheduleAsync(id, request, ct);
        return FromStatus(result, _nurses);
    }

    [HttpPost("{id:int}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<NurseScheduleResultDto>> AddLeave(int id, [FromBody] AddNurseLeaveRequest request, CancellationToken ct)
    {
        var result = await _nurses.AddLeaveAsync(id, request, ct);
        return FromStatus(result, _nurses);
    }

    [HttpDelete("{leaveId:int}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<NurseScheduleResultDto>> DeleteLeave(int leaveId, CancellationToken ct)
    {
        var result = await _nurses.DeleteLeaveAsync(leaveId, ct);
        return FromStatus(result, _nurses);
    }

    /// <summary>Bron formasi uchun: hamshira shu kuni ishlaydimi va ish vaqti (mehmon ham ko'ra oladi).</summary>
    [HttpGet("{id:int}")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<ActionResult<NurseDayInfo>> DayInfo(int id, [FromQuery] DateOnly date, CancellationToken ct)
    {
        var result = await _nurses.GetDayInfoAsync(id, date, ct);
        // Ta'til sababi (masalan, "kasal") - hamshiraning shaxsiy ma'lumoti: faqat Admin ko'radi.
        // Bemor va mehmon faqat "shu kuni ishlamaydi" degan belgini oladi.
        if (result is not null && !User.IsInRole("Admin"))
        {
            result.LeaveReason = null;
        }

        return FromStatus(result, _nurses);
    }

    /// <summary>
    /// Bron formasi ("Istalgan bo'sh hamshira") va admin uchun: shu vaqtda bo'sh, mos hamshiralar.
    /// Hech kim bo'sh bo'lmasa - shu tur/jinsdagi hamshiraning eng yaqin bo'sh vaqtlari (mehmon ham ko'ra oladi).
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public async Task<ActionResult<AvailableNursesDto>> Available(
        [FromQuery] DateOnly date, [FromQuery] string? time, [FromQuery] NurseType type, [FromQuery] Gender? gender,
        [FromQuery] string? serviceType, CancellationToken ct)
    {
        if (!TimeOnly.TryParseExact(time ?? string.Empty, "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var at))
        {
            ModelState.AddModelError(nameof(time), "Vaqt 'HH:mm' formatida bo'lishi kerak.");
            return ValidationProblem(ModelState);
        }

        var slot = new DateTimeOffset(date.ToDateTime(at), TimeSpan.Zero);
        var isHome = string.Equals(serviceType, BookingConstants.ServiceTypeHome, StringComparison.OrdinalIgnoreCase);
        var result = new AvailableNursesDto();

        if (slot > ClinicClock.Now)
        {
            var free = await _availability.FindFreeNursesAsync(type, gender, slot, isHome, ct: ct);
            result.Nurses = free.Select(f => new AvailableNurseItem { Id = f.Id, FullName = f.FullName }).ToList();
        }

        if (result.Nurses.Count == 0)
        {
            var times = await _availability.SuggestFreeTimesAsync(type, gender, slot, isHome, ct: ct);
            result.Suggestions = times.Select(t => new SuggestedTime
            {
                Date = t.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                Time = t.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)
            }).ToList();
        }

        return Ok(result);
    }
}

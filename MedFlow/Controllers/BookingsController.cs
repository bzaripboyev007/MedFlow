using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.BookingServices;
using MedFlow.Application.MedFlowServis.BookingServices.Concrete;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
public class BookingsController : ApiControllerBase
{
    private readonly IBookingService _bookings;

    public BookingsController(IBookingService bookings)
    {
        _bookings = bookings;
    }

    /// <summary>Onlayn bron so'rovi - ro'yxatdan o'tmagan mehmon ham yubora oladi.</summary>
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicBooking)]
    public async Task<ActionResult<BookingDto>> Create([FromBody] CreateBookingRequest request, CancellationToken ct)
    {
        var result = await _bookings.CreateAsync(request, ct);
        if (!_bookings.IsValid)
        {
            return FromStatus(result, _bookings);
        }

        return CreatedAtAction(nameof(GetById), new { id = result!.Id }, result);
    }

    /// <summary>Bronlar ro'yxati. Hamshira faqat o'ziga biriktirilganlarini ko'radi; bemorlarga yopiq.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionCode.BookingView)]
    public async Task<ActionResult<List<BookingDto>>> List([FromQuery] int? nurseId, CancellationToken ct)
    {
        // Bemor bu ro'yxatni ko'ra olmaydi: unda boshqa mijozlarning ismi, telefoni va manzili bor.
        if (User.IsPatient())
        {
            return Forbid();
        }

        var effectiveNurseId = User.IsNurse() ? User.GetLinkedNurseId() : nurseId;
        var result = await _bookings.ListAsync(effectiveNurseId, ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>
    /// Tizimga kirgan foydalanuvchining o'z bronlari (telefon raqami bo'yicha).
    /// Bemor bron qilgandan keyin ro'yxatni shu yerdan oladi - boshqalarning bronlari ko'rinmaydi.
    /// </summary>
    [HttpGet]
    [Authorize]
    public async Task<List<GetListBronDto>> GetListBron(CancellationToken ct)
        // Admin barcha bronlarni ko'radi (o'chirish uchun), qolganlar - faqat o'zinikini
        => await _bookings.GetListBronAsync(User.GetUserId(), User.IsInRole(RoleGroups.Admin), ct);

    /// <summary>
    /// Bronni o'chirish - faqat Admin. Yozuv bazadan o'chmaydi va statusi o'zgarmaydi (IS_DELETED = true):
    /// bemor va hamshira ro'yxatlaridan yo'qoladi, lekin dashboard va tushum hisobotida qoladi.
    /// </summary>
    [HttpDelete("{id:long}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<BookingDto>> Delete(long id, CancellationToken ct)
    {
        var result = await _bookings.DeleteAsync(id, ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>Kunlik tushum (bekor qilingan bronlarsiz). Sana "yyyy-MM-dd"; berilmasa - bugun. Faqat Admin.</summary>
    [HttpGet]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<BookingRevenueDto>> Revenue([FromQuery] string? date, CancellationToken ct)
    {
        var result = await _bookings.GetRevenueAsync(date, ct);
        return FromStatus(result, _bookings);
    }

    [HttpGet("{id:long}")]
    [Authorize(Policy = PermissionCode.BookingView)]
    public async Task<ActionResult<BookingDto>> GetById(long id, CancellationToken ct)
    {
        var result = await _bookings.GetByIdAsync(id, ct);
        if (!_bookings.IsValid)
        {
            return FromStatus(result, _bookings);
        }

        // Egalik tekshiruvi (IDOR himoyasi): boshqa hamshira/bemor begona bronni o'qiy olmaydi.
        if (!CanAccessBooking(result!))
        {
            return Forbid();
        }

        return Ok(result);
    }

    /// <summary>Hamshira bron holatini o'zgartiradi (Yangi -> Kelgan -> Jarayonda -> Yakunlandi).</summary>
    [HttpPatch("{id:long}")]
    [Authorize(Policy = PermissionCode.BookingUpdateStatus)]
    public async Task<ActionResult<BookingDto>> UpdateStatus(long id, [FromBody] UpdateBookingStatusRequest request, CancellationToken ct)
    {
        var existing = await _bookings.GetByIdAsync(id, ct);
        if (!_bookings.IsValid)
        {
            return FromStatus(existing, _bookings);
        }

        // Permission yetarli emas: hamshira faqat o'ziga biriktirilgan bron holatini o'zgartiradi.
        if (!CanAccessBooking(existing!))
        {
            return Forbid();
        }

        var result = await _bookings.UpdateStatusAsync(id, request.StatusId, ct);
        return FromStatus(result, _bookings);
    }

    private bool CanAccessBooking(BookingDto booking)
    {
        if (User.IsInRole("Admin")) return true;
        if (User.IsNurse()) return User.GetLinkedNurseId() == booking.NurseId;
        return false;
    }
}

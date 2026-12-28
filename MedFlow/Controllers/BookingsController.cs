using MedFlow.Application.Common;
using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.BookingServices;
using MedFlow.Application.MedFlowServis.BookingServices.Concrete;
using MedFlow.Application.MedFlowServis.CourseServices;
using MedFlow.Application.MedFlowServis.PatientServices.Concrete;
using MedFlow.Auth;
using MedFlow.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
public class BookingsController : ApiControllerBase
{
    private readonly IBookingService _bookings;

    private readonly IPatientService _patients;

    public BookingsController(IBookingService bookings, IPatientService patients)
    {
        _bookings = bookings;
        _patients = patients;
    }

    /// <summary>Onlayn bron so'rovi - ro'yxatdan o'tmagan mehmon ham yubora oladi.</summary>
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicBooking)]
    [Idempotent]
    public async Task<ActionResult<BookingDto>> Create([FromBody] CreateBookingRequest request, CancellationToken ct)
    {
        // Oila a'zosi kartasini faqat akkaunt egasi (yoki admin) tanlay oladi: aks holda begona bemorning
        // kartasiga (ismi, yoshi) bron yozib olish mumkin bo'lardi.
        if (request.PatientId is { } patientId && !User.IsInRole("Admin")
            && !(User.IsPatient() && User.GetLinkedPatientId() is { } ownerId
                 && await _patients.IsSelfOrChildAsync(ownerId, patientId, ct)))
        {
            return Forbid();
        }

        var result = await _bookings.CreateAsync(request, ct);
        if (!_bookings.IsValid)
        {
            return FromStatus(result, _bookings);
        }

        return CreatedAtAction(nameof(GetById), new { id = result!.Id }, result);
    }

    /// <summary>
    /// Bron retseptini yuklash (multipart, maydon nomi "file"). Qaytaradi - fayl kaliti, u Create'da
    /// PrescriptionFile sifatida yuboriladi. Bron formasi anonim bo'lgani uchun bu ham anonim, lekin limitli.
    /// </summary>
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicUpload)]
    [RequestSizeLimit(PrescriptionFileRules.MaxFileSizeBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = PrescriptionFileRules.MaxFileSizeBytes + 1024 * 1024)]
    public async Task<ActionResult<UploadPrescriptionResult>> UploadPrescription(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Fayl bo'sh." });
        }

        // Validatsiya uchun oqim "seek" qila olishi kerak - kichik fayl, xotiraga o'qiymiz
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        var key = await _bookings.UploadPrescriptionAsync(buffer, file.FileName, ct);
        return FromStatus(key is null ? null : new UploadPrescriptionResult(key, file.FileName), _bookings);
    }

    /// <summary>Bron retsepti fayli (rasm yoki PDF). Faqat shu bron hamshirasi yoki admin.</summary>
    [HttpGet("{id:long}")]
    [Authorize(Policy = PermissionCode.BookingView)]
    public async Task<IActionResult> Prescription(long id, CancellationToken ct)
    {
        var existing = await _bookings.GetByIdAsync(id, ct);
        if (!_bookings.IsValid)
        {
            return FromStatus(existing, _bookings).Result!;
        }

        if (!CanAccessBooking(existing!))
        {
            return Forbid();
        }

        var file = await _bookings.GetPrescriptionAsync(id, ct);
        if (file is null)
        {
            return FromStatus<object>(null, _bookings).Result!;
        }

        return File(file.Content, file.ContentType);
    }

    /// <summary>
    /// Bronlar ro'yxati. Hamshira faqat o'ziga biriktirilganlarini ko'radi; bemorlarga yopiq.
    /// includeDeleted - admin o'chirgan bronlar ham (dashboard ro'yxati sonlar bilan mos kelishi uchun). Faqat Admin'da ishlaydi.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = PermissionCode.BookingView)]
    public async Task<ActionResult<List<BookingDto>>> List([FromQuery] int? nurseId, [FromQuery] bool includeDeleted, CancellationToken ct)
    {
        // Bemor bu ro'yxatni ko'ra olmaydi: unda boshqa mijozlarning ismi, telefoni va manzili bor.
        if (User.IsPatient())
        {
            return Forbid();
        }

        var effectiveNurseId = User.IsNurse() ? User.GetLinkedNurseId() : nurseId;
        var result = await _bookings.ListAsync(effectiveNurseId, includeDeleted && User.IsInRole(RoleGroups.Admin), ct);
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

        // Bronni faqat unga biriktirilgan hamshira yakunlaydi - admin ham, boshqa hamshira ham emas.
        // Hamshira ishni davom ettira olmasa, admin bronni Reassign bilan boshqa hamshiraga o'tkazadi.
        if (request.StatusId == StatusIdConst.FINISHED && existing!.StatusId != StatusIdConst.FINISHED
            && !(User.IsNurse() && User.GetLinkedNurseId() == existing.NurseId))
        {
            ModelState.AddModelError(nameof(request.StatusId),
                "Bronni faqat unga biriktirilgan hamshira yakunlaydi. Kerak bo'lsa, bronni boshqa hamshiraga o'tkazing.");
            return ValidationProblem(ModelState);
        }

        var result = await _bookings.UpdateStatusAsync(id, request.StatusId, User.IsInRole("Admin"), ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>
    /// Hamshira bronni qabul qildi ("Qabul qildim"). Faqat shu bronga hozir biriktirilgan hamshira.
    /// 10 daqiqa ichida bosilmasa, bron boshqa bo'sh hamshiraga o'tadi.
    /// </summary>
    [HttpPost("{id:long}")]
    [Authorize(Policy = PermissionCode.BookingUpdateStatus)]
    public async Task<ActionResult<BookingDto>> NurseConfirm(long id, CancellationToken ct)
    {
        if (!User.IsNurse() || User.GetLinkedNurseId() is not { } nurseId)
        {
            return Forbid();
        }

        var result = await _bookings.NurseConfirmAsync(id, nurseId, ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>Admin bronni sabab bilan boshqa hamshiraga o'tkazadi (hamshira ishni davom ettira olmasa).</summary>
    [HttpPost("{id:long}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<BookingDto>> Reassign(long id, [FromBody] ReassignBookingRequest request, CancellationToken ct)
    {
        var result = await _bookings.ReassignAsync(id, request.NurseId, request.Reason, ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>
    /// Qabul paytida bemorga dori berish: ombordan ayiriladi va bron chekiga qo'shiladi.
    /// Faqat shu bronning hamshirasi yoki Admin.
    /// </summary>
    [HttpPost("{id:long}")]
    [Authorize(Policy = PermissionCode.SessionIssueMedicine)]
    public async Task<ActionResult<List<BookingMedicineDto>>> AddMedicine(long id, [FromBody] AddBookingMedicineRequest request, CancellationToken ct)
    {
        var existing = await _bookings.GetByIdAsync(id, ct);
        if (!_bookings.IsValid)
        {
            return FromStatus<List<BookingMedicineDto>>(null, _bookings);
        }

        if (!CanAccessBooking(existing!))
        {
            return Forbid();
        }

        var result = await _bookings.AddMedicineAsync(id, request.MedicineId, request.Quantity, request.AllergyAcknowledged, ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>Xato qo'shilgan dorini olib tashlash (omborga qaytadi). {id} - dori qatori Id'si.</summary>
    [HttpDelete("{id:long}")]
    [Authorize(Policy = PermissionCode.SessionIssueMedicine)]
    public async Task<ActionResult<List<BookingMedicineDto>>> RemoveMedicine(long id, CancellationToken ct)
    {
        var bookingId = await _bookings.GetBookingIdOfMedicineAsync(id, ct);
        if (bookingId is null)
        {
            return NotFound(new { error = $"Dori qatori (Id={id}) topilmadi." });
        }

        var existing = await _bookings.GetByIdAsync(bookingId.Value, ct);
        if (!_bookings.IsValid)
        {
            return FromStatus<List<BookingMedicineDto>>(null, _bookings);
        }

        if (!CanAccessBooking(existing!))
        {
            return Forbid();
        }

        var result = await _bookings.RemoveMedicineAsync(id, ct);
        return FromStatus(result, _bookings);
    }

    // --- To'lovlar: avans, qisman to'lov, qarzdorlar (2.4) ---

    /// <summary>Bron bo'yicha pul qabul qilish. Kassir (dorixonachi) yoki admin.</summary>
    [HttpPost("{id:long}")]
    [Authorize(Policy = PermissionCode.PaymentCreate)]
    [Idempotent]
    public async Task<ActionResult<GetListBronDto>> ReceivePayment(long id, [FromBody] ReceiveBookingPaymentRequest request, CancellationToken ct)
    {
        var result = await _bookings.ReceivePaymentAsync(id, request, User.GetUserId(), ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>Xato kiritilgan to'lovni o'chirish - faqat admin.</summary>
    [HttpDelete("{paymentId:long}")]
    [Authorize(Roles = RoleGroups.Admin)]
    public async Task<ActionResult<GetListBronDto>> DeletePayment(long paymentId, CancellationToken ct)
    {
        var result = await _bookings.DeletePaymentAsync(paymentId, ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>Qarzdorlar ro'yxati: yakunlangan, lekin to'liq to'lanmagan bronlar.</summary>
    /// <summary>Bemor o'z "Yangi" bronini boshqa vaqtga ko'chiradi (kamida 45 daqiqa oldin).</summary>
    [HttpPost("{id:long}")]
    [Authorize]
    public async Task<ActionResult<GetListBronDto>> PatientReschedule(long id, [FromBody] PatientRescheduleRequest request, CancellationToken ct)
    {
        var result = await _bookings.PatientRescheduleAsync(id, request, User.GetUserId(), ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>
    /// Bronni davolash kursiga aylantiradi (bemor topiladi/yaratiladi, retsept ko'chiriladi, kurs ochiladi).
    /// Faqat shu bronning hamshirasi yoki Admin.
    /// </summary>
    [HttpPost("{id:long}")]
    [Authorize(Policy = PermissionCode.BookingUpdateStatus)]
    public async Task<ActionResult<CourseDto>> ConvertToCourse(long id, [FromBody] ConvertBookingToCourseRequest request, CancellationToken ct)
    {
        var existing = await _bookings.GetByIdAsync(id, ct);
        if (!_bookings.IsValid)
        {
            return FromStatus<CourseDto>(null, _bookings);
        }

        if (!CanAccessBooking(existing!))
        {
            return Forbid();
        }

        var result = await _bookings.ConvertToCourseAsync(id, request, ct);
        return FromStatus(result, _bookings);
    }

    /// <summary>Bemor o'z "Yangi" bronini bekor qiladi (kamida 45 daqiqa oldin).</summary>
    [HttpPost("{id:long}")]
    [Authorize]
    public async Task<ActionResult<GetListBronDto>> PatientCancel(long id, CancellationToken ct)
    {
        var result = await _bookings.PatientCancelAsync(id, User.GetUserId(), ct);
        return FromStatus(result, _bookings);
    }

    [HttpGet]
    [Authorize(Policy = PermissionCode.PaymentCreate)]
    public async Task<ActionResult<BookingDebtorsDto>> Debtors(CancellationToken ct)
    {
        return Ok(await _bookings.GetDebtorsAsync(ct));
    }

    private bool CanAccessBooking(BookingDto booking)
    {
        if (User.IsInRole("Admin")) return true;
        if (User.IsNurse()) return User.GetLinkedNurseId() == booking.NurseId;
        return false;
    }
}

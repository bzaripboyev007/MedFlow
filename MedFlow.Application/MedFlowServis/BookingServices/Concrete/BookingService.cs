using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

public class BookingService : StatusGenericHandler, IBookingService
{
    private readonly IUnitOfWork _uow;
    private readonly INurseAvailabilityService _availability;
    private readonly PricingOptions _pricing;
    private readonly IFileStorageService _fileStorage;
    private readonly INotificationSender _notifications;

    public BookingService(
        IUnitOfWork uow,
        INurseAvailabilityService availability,
        IOptions<PricingOptions> pricing,
        IFileStorageService fileStorage,
        INotificationSender notifications)
    {
        _uow = uow;
        _availability = availability;
        _pricing = pricing.Value;
        _fileStorage = fileStorage;
        _notifications = notifications;
    }

    public async Task<string?> UploadPrescriptionAsync(Stream content, string fileName, CancellationToken ct = default)
    {
        // Klient yuborgan Content-Type'ga ishonilmaydi: tur kengaytma va fayl mazmunidan aniqlanadi.
        if (!PrescriptionFileRules.TryValidate(content, fileName, out var safeContentType, out var error))
        {
            AddError(error!);
            return null;
        }

        return await _fileStorage.SaveAsync(content, fileName, safeContentType, ct);
    }

    public async Task<StoredFile?> GetPrescriptionAsync(long bookingId, CancellationToken ct = default)
    {
        var booking = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={bookingId}) topilmadi.");
            return null;
        }

        if (BookingPrescription.IsStorageKey(booking.PrescriptionFile))
        {
            var file = await _fileStorage.OpenReadAsync(booking.PrescriptionFile, ct);
            if (file is null)
            {
                AddError("Retsept fayli xotirada topilmadi.");
            }

            return file;
        }

        // Eski bronlar: retsept bazada Base64 data URL sifatida. Birinchi ochilganda fayl xotirasiga
        // ko'chiriladi va ustun tozalanadi - shu tariqa baza asta-sekin og'ir matndan xalos bo'ladi.
        if (BookingPrescription.TryDecodeDataUrl(booking.PrescriptionUrl, out var bytes, out var extension))
        {
            using var content = new MemoryStream(bytes);
            var fileName = "retsept" + extension;
            if (!PrescriptionFileRules.TryValidate(content, fileName, out var contentType, out _))
            {
                AddError("Eski retsept fayli buzilgan yoki ruxsat etilmagan turda.");
                return null;
            }

            booking.PrescriptionFile = await _fileStorage.SaveAsync(content, fileName, contentType, ct);
            booking.PrescriptionUrl = null;
            _uow.Bookings.Update(booking);
            await _uow.SaveChangesAsync(ct);

            return new StoredFile(new MemoryStream(bytes), contentType);
        }

        AddError("Bu bronga retsept biriktirilmagan.");
        return null;
    }

    public async Task<BookingDto?> CreateAsync(CreateBookingRequest request, CancellationToken ct = default)
    {
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var phone = request.Phone?.Trim() ?? string.Empty;
        var patientType = request.PatientType?.Trim().ToLowerInvariant() ?? string.Empty;
        var serviceType = request.ServiceType?.Trim().ToLowerInvariant() ?? string.Empty;
        var address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();

        if (fullName.Length == 0)
        {
            AddError("Ism va familiyani kiriting.");
            return null;
        }

        if (phone.Length < 9)
        {
            AddError("Telefon raqamini to'g'ri kiriting.");
            return null;
        }

        if (patientType != BookingConstants.PatientTypeAdult && patientType != BookingConstants.PatientTypeChild)
        {
            AddError("Bemor toifasi noto'g'ri (adult yoki child bo'lishi kerak).");
            return null;
        }

        if (serviceType != BookingConstants.ServiceTypeHome && serviceType != BookingConstants.ServiceTypeClinic)
        {
            AddError("Xizmat turi noto'g'ri (home yoki clinic bo'lishi kerak).");
            return null;
        }

        if (serviceType == BookingConstants.ServiceTypeHome && (address is null || address.Length < 5))
        {
            AddError("Uyga chaqirish uchun aniq manzilni kiriting.");
            return null;
        }

        if (string.IsNullOrWhiteSpace(request.BookingDate))
        {
            AddError("Bron kunini tanlang.");
            return null;
        }

        if (string.IsNullOrWhiteSpace(request.BookingTime))
        {
            AddError("Bron vaqtini tanlang.");
            return null;
        }

        // Sana/vaqt formatini qat'iy tekshiramiz va normallashtirilgan ko'rinishda saqlaymiz (X-13).
        // Aks holda "2026-13-45" kabi qiymat nvarchar(10) ustunga tushib, keyinchalik
        // NurseAvailabilityService solishtiruvini buzardi.
        if (!DateOnly.TryParseExact(request.BookingDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var bookingDate))
        {
            AddError("Bron kuni 'yyyy-MM-dd' formatida bo'lishi kerak.");
            return null;
        }

        if (!TimeOnly.TryParseExact(request.BookingTime.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var bookingTime))
        {
            AddError("Bron vaqti 'HH:mm' formatida bo'lishi kerak.");
            return null;
        }

        // Bron vaqti mahalliy "devor soati" sifatida saqlanadi (ClinicClock).
        var slot = new DateTimeOffset(bookingDate.ToDateTime(bookingTime), TimeSpan.Zero);
        if (slot <= ClinicClock.Now)
        {
            AddError("O'tib ketgan vaqtga bron qilib bo'lmaydi. Kelgusi vaqtni tanlang.");
            return null;
        }

        var nurse = await _uow.Nurses.GetByIdAsync(request.NurseId, ct);
        if (nurse is null)
        {
            AddError($"{nameof(Nurse)} (Id={request.NurseId}) topilmadi.");
            return null;
        }

        if (!nurse.IsActive)
        {
            AddError("Tanlangan hamshira hozircha faol emas. Boshqa hamshirani tanlang.");
            return null;
        }

        // Ish jadvali/ta'til - aniq sabab bilan ("hamshira shu kuni ta'tilda", "ish vaqti 09:00-18:00")
        if (await _availability.GetWorkTimeProblemAsync(nurse.Id, new[] { slot }, ct) is { } workProblem)
        {
            AddError(workProblem);
            return null;
        }

        // Bron yaratishdan oldin hamshira shu vaqtda bo'sh ekaniga ishonch hosil qilamiz:
        // mavjud seanslar (kurslar) va boshqa bronlar hisobga olinadi (X-8).
        if (!await _availability.IsAvailableForAllAsync(nurse.Id, new[] { slot }, ct,
                newIsHome: serviceType == BookingConstants.ServiceTypeHome))
        {
            AddError("Tanlangan hamshira bu vaqtda band. Boshqa vaqtni tanlang.");
            return null;
        }

        string? prescriptionKey = null;
        if (!string.IsNullOrWhiteSpace(request.PrescriptionFile))
        {
            prescriptionKey = request.PrescriptionFile.Trim();
            if (!BookingPrescription.IsStorageKey(prescriptionKey))
            {
                AddError("Retsept fayli noto'g'ri. Faylni qaytadan yuklang.");
                return null;
            }
        }

        var visitPrice = nurse.PricePerVisit > 0 ? nurse.PricePerVisit : _pricing.DefaultNurseVisitPrice;
        var totalPrice = visitPrice + (serviceType == BookingConstants.ServiceTypeHome ? _pricing.HomeVisitFee : 0m);

        var booking = new Booking
        {
            FullName = fullName,
            Phone = phone,
            PatientType = patientType,
            ServiceType = serviceType,
            Address = serviceType == BookingConstants.ServiceTypeHome ? address : null,
            Landmark = serviceType == BookingConstants.ServiceTypeHome
                ? (string.IsNullOrWhiteSpace(request.Landmark) ? null : request.Landmark.Trim())
                : null,
            NurseId = nurse.Id,
            BookingDate = bookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            BookingTime = bookingTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            // Faqat UploadPrescription qaytargan fayl kaliti. Base64 endi bazaga yozilmaydi.
            PrescriptionFile = prescriptionKey,
            StatusId = StatusIdConst.CREATED,
            TotalPrice = totalPrice,
            CreatedAt = DateTimeOffset.UtcNow
        };

        // Bron CREATED ("Yangi") holatida qoladi - hamshira o'zi "Kelgan" -> "Jarayonda" -> "Yakunlandi" qiladi.
        // Shunda hamshira qaysi bronni hali ko'rmaganini biladi.
        await _uow.Bookings.AddAsync(booking, ct);
        await _uow.SaveChangesAsync(ct);

        booking.Nurse = nurse;
        booking.Status = (await _uow.EnumStatuses.GetByIdAsync(booking.StatusId, ct))!;

        // Bemorga tasdiq, hamshiraga yangi bron haqida (Telegram bog'langan bo'lsa)
        var place = booking.ServiceType == BookingConstants.ServiceTypeHome
            ? $"Uyga: {booking.Address}"
            : "Klinikada";
        await _notifications.NotifyPhoneAsync(booking.Phone,
            $"✅ Bron qabul qilindi (#{booking.Id}).\n" +
            $"Sana: {booking.BookingDate} {booking.BookingTime}\n" +
            $"Hamshira: {nurse.FullName}\n{place}\n" +
            $"Xizmat narxi: {Money(booking.TotalPrice)}", ct);
        await _notifications.NotifyNurseAsync(nurse.Id,
            $"🆕 Yangi bron #{booking.Id}: {booking.FullName}, {booking.BookingDate} {booking.BookingTime}, {place}. Tel: {booking.Phone}", ct);

        return EntityProjection<Booking, BookingDto>.Map(booking);
    }

    public async Task<List<BookingDto>> ListAsync(int? nurseId = null, CancellationToken ct = default)
    {
        var query = _uow.Bookings.Query().Where(b => !b.IsDeleted);

        if (nurseId is { } id)
        {
            query = query.Where(b => b.NurseId == id);
        }

        var list = await query
            .OrderByDescending(b => b.CreatedAt)
            .ProjectTo<BookingDto>()
            .ToListAsync(ct);
        await FillMedicinesAsync(list, ct);
        return list;
    }

    public async Task<List<GetListBronDto>> GetListBronAsync(long userId, bool includeAll = false, CancellationToken ct = default)
    {
        var query = _uow.Bookings.Query().Where(b => !b.IsDeleted);

        if (!includeAll)
        {
            var userPhone = await _uow.Users.Query()
                .Where(u => u.Id == userId)
                .Select(u => u.PhoneNumber)
                .FirstOrDefaultAsync(ct);

            if (string.IsNullOrWhiteSpace(userPhone))
            {
                return new List<GetListBronDto>();
            }

            // Bronda bemor bilan bog'lovchi ustun yo'q - telefon raqami bo'yicha topamiz.
            // Bron formasiga raqam turlicha yozilgan bo'lishi mumkin: "+998..." va "998..." ikkalasi ham.
            var phoneForms = PhoneNumberNormalizer.StorageForms(userPhone).Append(userPhone.Trim()).Distinct().ToArray();
            query = query.Where(b => phoneForms.Contains(b.Phone));
        }

        var list = await query
            .OrderByDescending(b => b.CreatedAt)
            .ProjectTo<GetListBronDto>()
            .ToListAsync(ct);
        await FillMedicinesAsync(list, ct);
        return list;
    }

    public async Task<BookingRevenueDto?> GetRevenueAsync(string? date, CancellationToken ct = default)
    {
        DateOnly day;
        if (string.IsNullOrWhiteSpace(date))
        {
            day = ClinicClock.Today;
        }
        else if (!DateOnly.TryParseExact(date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            AddError("Sana 'yyyy-MM-dd' formatida bo'lishi kerak.");
            return null;
        }

        // BOOKING_DATE matn ko'rinishida ("yyyy-MM-dd") saqlanadi.
        var dayText = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var bookings = await _uow.Bookings.Query()
            // Admin o'chirgan bronlar ham hisobotga kiradi (IsDeleted filtrlanmaydi)
            .Where(b => b.BookingDate == dayText
                        && b.StatusId != StatusIdConst.CANCELED)
            .OrderBy(b => b.BookingTime)
            .ThenBy(b => b.Id)
            .Select(b => new BookingRevenueItemDto
            {
                BookingId = b.Id,
                FullName = b.FullName,
                ServiceType = b.ServiceType,
                TotalPrice = b.TotalPrice
            })
            .ToListAsync(ct);

        // Bron faqat jami narxni saqlaydi: yo'l haqi xizmat turidan, xizmat haqi ayirmadan topiladi.
        var homeVisitTotal = bookings
            .Where(b => b.ServiceType == BookingConstants.ServiceTypeHome)
            .Sum(b => Math.Min(_pricing.HomeVisitFee, b.TotalPrice));
        var serviceAndTravel = bookings.Sum(b => b.TotalPrice);

        // Qabul paytida berilgan dorilar ham shu kun tushumiga kiradi
        var bookingIds = bookings.Select(b => b.BookingId).ToList();
        var medicineByBooking = await _uow.BookingMedicines.Query()
            .Where(m => bookingIds.Contains(m.BookingId))
            .GroupBy(m => m.BookingId)
            .Select(g => new { BookingId = g.Key, Sum = g.Sum(x => x.TotalPrice) })
            .ToDictionaryAsync(x => x.BookingId, x => x.Sum, ct);
        foreach (var item in bookings)
        {
            item.MedicinesTotal = medicineByBooking.GetValueOrDefault(item.BookingId);
        }
        var medicineTotal = medicineByBooking.Values.Sum();

        return new BookingRevenueDto
        {
            ServiceTotal = serviceAndTravel - homeVisitTotal,
            HomeVisitTotal = homeVisitTotal,
            MedicineTotal = medicineTotal,
            Total = serviceAndTravel + medicineTotal,
            Items = bookings
        };
    }

    public async Task<BookingDto?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        var booking = await _uow.Bookings.Query()
            .Include(b => b.Nurse)
            .Include(b => b.Status)
            .FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);

        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={id}) topilmadi.");
            return null;
        }

        return await MapWithMedicinesAsync(booking, ct);
    }

    public async Task<BookingDto?> DeleteAsync(long id, CancellationToken ct = default)
    {
        var booking = await _uow.Bookings.Query()
            .Include(b => b.Nurse)
            .Include(b => b.Status)
            .FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);

        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={id}) topilmadi yoki allaqachon o'chirilgan.");
            return null;
        }

        // Jismonan o'chirmaymiz va statusga tegmaymiz - bron faqat bemor/hamshiradan yashiriladi,
        // dashboard va tushum hisobotida asl holati bilan qoladi
        booking.IsDeleted = true;
        booking.DeletedAt = DateTimeOffset.UtcNow;
        _uow.Bookings.Update(booking);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<Booking, BookingDto>.Map(booking);
    }

    public async Task<BookingDto?> UpdateStatusAsync(long id, int? statusId, CancellationToken ct = default)
    {
        if (statusId is not { } newStatus || !StatusIdConst.AllowedBookingStatuses.Contains(newStatus))
        {
            var allowed = string.Join(", ", StatusIdConst.AllowedBookingStatuses);
            AddError($"Holat noto'g'ri. Ruxsat etilganlar: {allowed}.");
            return null;
        }

        var booking = await _uow.Bookings.Query()
            .Include(b => b.Nurse)
            .Include(b => b.Status)
            .FirstOrDefaultAsync(b => b.Id == id && !b.IsDeleted, ct);

        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={id}) topilmadi.");
            return null;
        }

        var oldStatus = booking.StatusId;
        booking.StatusId = newStatus;
        booking.Status = (await _uow.EnumStatuses.GetByIdAsync(newStatus, ct))!;
        _uow.Bookings.Update(booking);
        await _uow.SaveChangesAsync(ct);

        var dto = await MapWithMedicinesAsync(booking, ct);

        if (oldStatus != newStatus && newStatus == StatusIdConst.FINISHED)
        {
            // Tashrif yakunlandi - bemorga chek: xizmat + dorilar (bir xil dorilar bitta qatorda)
            var lines = dto.Medicines
                .GroupBy(m => new { m.MedicineName, m.UnitPrice })
                .Select(g => $"• {g.Key.MedicineName} {Money(g.Key.UnitPrice)} ({g.Sum(x => x.Quantity)} dona) = {Money(g.Sum(x => x.TotalPrice))}");
            var medicines = dto.Medicines.Count > 0
                ? "Dorilar:\n" + string.Join("\n", lines) + $"\nDorilar jami: {Money(dto.MedicinesTotal)}\n"
                : string.Empty;
            await _notifications.NotifyPhoneAsync(booking.Phone,
                $"🧾 Chek (bron #{booking.Id}, {booking.BookingDate} {booking.BookingTime})\n" +
                $"Hamshiralik xizmati: {Money(dto.TotalPrice)}\n{medicines}" +
                $"Jami to'lov: {Money(dto.GrandTotal)}\nSog'ayib keting! MedFlow", ct);
        }
        else if (oldStatus != newStatus && newStatus == StatusIdConst.CANCELED)
        {
            await _notifications.NotifyPhoneAsync(booking.Phone,
                $"❌ Bron #{booking.Id} ({booking.BookingDate} {booking.BookingTime}) bekor qilindi.", ct);
        }

        return dto;
    }

    public async Task<List<BookingMedicineDto>?> AddMedicineAsync(long bookingId, int medicineId, int quantity, CancellationToken ct = default)
    {
        if (quantity <= 0)
        {
            AddError("Miqdor 0 dan katta bo'lishi kerak.");
            return null;
        }

        var booking = await _uow.Bookings.Query()
            .FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={bookingId}) topilmadi.");
            return null;
        }

        // Dori faqat bemor kelgan va muolaja davom etayotgan paytda yoziladi
        if (booking.StatusId is not (StatusIdConst.ACCEPTED or StatusIdConst.EXECUTING))
        {
            AddError("Dori faqat \"Kelgan\" yoki \"Jarayonda\" holatidagi bronga qo'shiladi.");
            return null;
        }

        var medicine = await _uow.Medicines.GetByIdAsync(medicineId, ct);
        if (medicine is null)
        {
            AddError($"{nameof(Medicine)} (Id={medicineId}) topilmadi.");
            return null;
        }

        if (medicine.ExpiryDate.Date < ClinicClock.Today.ToDateTime(TimeOnly.MinValue))
        {
            AddError($"\"{medicine.Name}\" ning yaroqlilik muddati o'tgan - berib bo'lmaydi.");
            return null;
        }

        if (medicine.StockQty < quantity)
        {
            AddError($"Omborda \"{medicine.Name}\" yetarli emas (qoldiq: {medicine.StockQty}).");
            return null;
        }

        // Ombordan darhol ayiriladi. Ikki hamshira bir vaqtda oxirgi dorini bersa - xmin (concurrency token)
        // ikkinchisini to'xtatadi va 409 qaytadi.
        medicine.StockQty -= quantity;
        _uow.Medicines.Update(medicine);

        await _uow.BookingMedicines.AddAsync(new BookingMedicine
        {
            BookingId = booking.Id,
            MedicineId = medicine.Id,
            NurseId = booking.NurseId,
            Quantity = quantity,
            UnitPrice = medicine.Price,
            TotalPrice = medicine.Price * quantity,
            IssuedAt = DateTimeOffset.UtcNow
        }, ct);

        await _uow.SaveChangesAsync(ct);
        return await LoadMedicinesAsync(booking.Id, ct);
    }

    public async Task<List<BookingMedicineDto>?> RemoveMedicineAsync(long itemId, CancellationToken ct = default)
    {
        var item = await _uow.BookingMedicines.Query()
            .Include(m => m.Booking)
            .Include(m => m.Medicine)
            .FirstOrDefaultAsync(m => m.Id == itemId, ct);
        if (item is null)
        {
            AddError($"Dori qatori (Id={itemId}) topilmadi.");
            return null;
        }

        // Yakunlangan bron cheki o'zgarmasin
        if (item.Booking.StatusId is not (StatusIdConst.ACCEPTED or StatusIdConst.EXECUTING))
        {
            AddError("Yakunlangan yoki bekor qilingan bronning dorilarini o'zgartirib bo'lmaydi.");
            return null;
        }

        // Ishlatilmagan dori omborga qaytadi
        item.Medicine.StockQty += item.Quantity;
        _uow.Medicines.Update(item.Medicine);
        _uow.BookingMedicines.Remove(item);

        await _uow.SaveChangesAsync(ct);
        return await LoadMedicinesAsync(item.BookingId, ct);
    }

    public async Task<long?> GetBookingIdOfMedicineAsync(long itemId, CancellationToken ct = default)
    {
        return await _uow.BookingMedicines.Query()
            .Where(m => m.Id == itemId)
            .Select(m => (long?)m.BookingId)
            .FirstOrDefaultAsync(ct);
    }

    private static string Money(decimal value) =>
        value.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ') + " so'm";

    private async Task<BookingDto> MapWithMedicinesAsync(Booking booking, CancellationToken ct)
    {
        var dto = EntityProjection<Booking, BookingDto>.Map(booking);
        await FillMedicinesAsync(new[] { dto }, ct);
        return dto;
    }

    private Task<List<BookingMedicineDto>> LoadMedicinesAsync(long bookingId, CancellationToken ct)
    {
        return _uow.BookingMedicines.Query()
            .Where(m => m.BookingId == bookingId)
            .OrderBy(m => m.IssuedAt)
            .ThenBy(m => m.Id)
            .Select(ToDto)
            .ToListAsync(ct);
    }

    /// <summary>Bronlar ro'yxatiga dorilarini bitta so'rovda qo'shadi (har bron uchun alohida emas).</summary>
    private async Task FillMedicinesAsync(IEnumerable<IHaveBookingMedicines> bookings, CancellationToken ct)
    {
        var list = bookings.ToList();
        if (list.Count == 0) return;

        var ids = list.Select(b => b.Id).ToList();
        var items = await _uow.BookingMedicines.Query()
            .Where(m => ids.Contains(m.BookingId))
            .OrderBy(m => m.IssuedAt)
            .ThenBy(m => m.Id)
            .Select(m => new { m.BookingId, Dto = new BookingMedicineDto
            {
                Id = m.Id,
                MedicineId = m.MedicineId,
                MedicineName = m.Medicine.Name,
                Unit = m.Medicine.Unit,
                Quantity = m.Quantity,
                UnitPrice = m.UnitPrice,
                TotalPrice = m.TotalPrice,
                IssuedAt = m.IssuedAt
            } })
            .ToListAsync(ct);

        var byBooking = items.ToLookup(x => x.BookingId, x => x.Dto);
        foreach (var booking in list)
        {
            booking.Medicines = byBooking[booking.Id].ToList();
            booking.MedicinesTotal = booking.Medicines.Sum(m => m.TotalPrice);
        }

        // To'lovlar ham shu yerda: GrandTotal dorilarga bog'liq, shuning uchun dorilardan keyin
        await FillPaymentsAsync(list.OfType<IHaveBookingPayments>(), ct);
    }

    private async Task FillPaymentsAsync(IEnumerable<IHaveBookingPayments> bookings, CancellationToken ct)
    {
        var list = bookings.ToList();
        if (list.Count == 0) return;

        var ids = list.Select(b => b.Id).ToList();
        var payments = await _uow.BookingPayments.Query()
            .Where(p => ids.Contains(p.BookingId))
            .OrderBy(p => p.ReceivedAt)
            .Select(p => new
            {
                p.BookingId,
                Dto = new BookingPaymentDto
                {
                    Id = p.Id,
                    Amount = p.Amount,
                    Method = p.Method,
                    Note = p.Note,
                    ReceivedByName = p.ReceivedBy != null ? p.ReceivedBy.FullName : null,
                    ReceivedAt = p.ReceivedAt
                }
            })
            .ToListAsync(ct);

        var byBooking = payments.ToLookup(x => x.BookingId, x => x.Dto);
        foreach (var booking in list)
        {
            booking.Payments = byBooking[booking.Id].ToList();
            booking.PaidTotal = booking.Payments.Sum(p => p.Amount);
        }
    }

    public async Task<GetListBronDto?> ReceivePaymentAsync(long bookingId, ReceiveBookingPaymentRequest request, long? receivedByUserId, CancellationToken ct = default)
    {
        if (request.Amount <= 0)
        {
            AddError("To'lov summasi 0 dan katta bo'lishi kerak.");
            return null;
        }

        if (!Enum.IsDefined(request.Method))
        {
            AddError("To'lov usuli noto'g'ri.");
            return null;
        }

        var booking = await LoadBronAsync(bookingId, ct);
        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={bookingId}) topilmadi.");
            return null;
        }

        if (booking.StatusId == StatusIdConst.CANCELED)
        {
            AddError("Bekor qilingan bron uchun to'lov qabul qilinmaydi.");
            return null;
        }

        var remaining = booking.GrandTotal - booking.PaidTotal;
        if (remaining <= 0)
        {
            AddError("Bu bron to'liq to'langan.");
            return null;
        }

        if (request.Amount > remaining)
        {
            AddError($"Summa qarzdan ko'p. Qolgan to'lov: {Money(remaining)}.");
            return null;
        }

        await _uow.BookingPayments.AddAsync(new BookingPayment
        {
            BookingId = bookingId,
            Amount = request.Amount,
            Method = request.Method,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            ReceivedByUserId = receivedByUserId,
            ReceivedAt = DateTimeOffset.UtcNow
        }, ct);
        await _uow.SaveChangesAsync(ct);

        var updated = (await LoadBronAsync(bookingId, ct))!;
        var phone = await _uow.Bookings.Query().Where(b => b.Id == bookingId).Select(b => b.Phone).FirstAsync(ct);
        await _notifications.NotifyPhoneAsync(phone,
            $"💳 To'lov qabul qilindi: {Money(request.Amount)} (bron #{bookingId}).\n" +
            (updated.Debt > 0
                ? $"Qolgan to'lov: {Money(updated.Debt)}"
                : "Bron to'liq to'landi. Rahmat!"), ct);

        return updated;
    }

    public async Task<GetListBronDto?> DeletePaymentAsync(long paymentId, CancellationToken ct = default)
    {
        var payment = await _uow.BookingPayments.GetByIdAsync(paymentId, ct);
        if (payment is null)
        {
            AddError($"{nameof(BookingPayment)} (Id={paymentId}) topilmadi.");
            return null;
        }

        _uow.BookingPayments.Remove(payment);
        await _uow.SaveChangesAsync(ct);

        return await LoadBronAsync(payment.BookingId, ct);
    }

    public async Task<BookingDebtorsDto> GetDebtorsAsync(CancellationToken ct = default)
    {
        // Tashrif bo'lib o'tgan (yakunlangan) bronlar; dorilar va to'lovlar bitta so'rov bilan to'ldiriladi,
        // qarz (jami - to'langan) xotirada hisoblanadi - ichma-ich agregatlarsiz, ishonchli SQL.
        var all = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.StatusId == StatusIdConst.FINISHED)
            .OrderBy(b => b.BookingDate)
            .ThenBy(b => b.BookingTime)
            .ProjectTo<GetListBronDto>()
            .ToListAsync(ct);

        await FillMedicinesAsync(all, ct);
        var list = all.Where(b => b.Debt > 0).ToList();

        return new BookingDebtorsDto
        {
            Items = list,
            Count = list.Count,
            TotalDebt = list.Sum(b => b.Debt)
        };
    }

    private async Task<GetListBronDto?> LoadBronAsync(long bookingId, CancellationToken ct)
    {
        var dto = await _uow.Bookings.Query()
            .Where(b => b.Id == bookingId && !b.IsDeleted)
            .ProjectTo<GetListBronDto>()
            .FirstOrDefaultAsync(ct);

        if (dto is not null)
        {
            await FillMedicinesAsync(new[] { dto }, ct);
        }

        return dto;
    }

    private static readonly System.Linq.Expressions.Expression<Func<BookingMedicine, BookingMedicineDto>> ToDto = m => new BookingMedicineDto
    {
        Id = m.Id,
        MedicineId = m.MedicineId,
        MedicineName = m.Medicine.Name,
        Unit = m.Medicine.Unit,
        Quantity = m.Quantity,
        UnitPrice = m.UnitPrice,
        TotalPrice = m.TotalPrice,
        IssuedAt = m.IssuedAt
    };
}

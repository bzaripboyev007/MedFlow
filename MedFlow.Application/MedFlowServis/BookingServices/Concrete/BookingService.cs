using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.CourseServices;
using MedFlow.Application.MedFlowServis.CourseServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MedFlow.Application.MedFlowServis.PharmacyServices.Stock;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

public class BookingService : StatusGenericHandler, IBookingService
{
    private readonly IUnitOfWork _uow;
    private readonly INurseAvailabilityService _availability;
    private readonly PricingOptions _pricing;
    private readonly IFileStorageService _fileStorage;
    private readonly INotificationSender _notifications;
    private readonly IMedicineStockService _stock;
    private readonly ICourseService _courses;

    public BookingService(
        IUnitOfWork uow,
        INurseAvailabilityService availability,
        IOptions<PricingOptions> pricing,
        IFileStorageService fileStorage,
        INotificationSender notifications,
        IMedicineStockService stock,
        ICourseService courses)
    {
        _courses = courses;
        _stock = stock;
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

        var key = await _fileStorage.SaveAsync(content, fileName, safeContentType, ct);
        // Kalit "kutilmoqda" deb qayd etiladi: bronda faqat shu yo'l bilan berilgan va hali ishlatilmagan
        // kalit qabul qilinadi; 24 soatda bronga biriktirilmasa fayl o'chiriladi.
        await _uow.AddPendingUploadAsync(key, ct);
        return key;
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
        // Telefon kanonik "+998..." ko'rinishida saqlanadi: "Mening bronlarim" shu raqam bo'yicha topiladi.
        var phone = PhoneNumberNormalizer.Normalize(request.Phone);
        var patientType = request.PatientType?.Trim().ToLowerInvariant() ?? string.Empty;
        var serviceType = request.ServiceType?.Trim().ToLowerInvariant() ?? string.Empty;
        var address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();

        if (fullName.Length == 0)
        {
            AddError("Ism va familiyani kiriting.");
            return null;
        }

        if (fullName.Length > 200)
        {
            AddError("Ism juda uzun.");
            return null;
        }

        if (!PhoneNumberNormalizer.IsValidUzbek(phone))
        {
            AddError(PhoneNumberNormalizer.InvalidMessage);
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

        if (address is { Length: > 500 } || request.Landmark is { Length: > 300 })
        {
            AddError("Manzil yoki mo'ljal juda uzun.");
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
        var homeVisitFee = serviceType == BookingConstants.ServiceTypeHome ? _pricing.HomeVisitFee : 0m;
        var totalPrice = visitPrice + homeVisitFee;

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
            HomeVisitFee = homeVisitFee,
            CreatedAt = DateTimeOffset.UtcNow
        };

        // Bron 'Yangi' (CREATED) holatida qoladi: ilgari darhol 'Jarayonda' (EXECUTING) ga o'tkazilardi va
        // hali kelmagan bemor tushum hisobotida ham, "oxirgi tashrif" sanasida ham hisoblanib ketardi.
        // Bandlik tekshiruvi va yozish bitta qulf ostida: ikki kishi bir vaqtni parallel band qila olmaydi.
        // Bron telefon tasdig'isiz qabul qilinadi, shuning uchun bitta raqamga bir vaqtda ochiq bronlar soni
        // cheklanadi: hamshira jadvalini bitta raqam bilan to'ldirib tashlab bo'lmasin.
        var phoneForms = PhoneNumberNormalizer.StorageForms(phone).Append(phone).Distinct().ToArray();
        var today = ClinicClock.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var tooMany = false;
        var uploadMissing = false;

        var created = await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireScheduleLockAsync(ct);

            var openCount = await _uow.Bookings.Query()
                .CountAsync(b => !b.IsDeleted && phoneForms.Contains(b.Phone)
                                 && (b.StatusId == StatusIdConst.CREATED || b.StatusId == StatusIdConst.ACCEPTED)
                                 && string.Compare(b.BookingDate, today) >= 0, ct);
            if (openCount >= BookingConstants.MaxOpenBookingsPerPhone)
            {
                tooMany = true;
                return false;
            }

            // Mavjud seanslar (kurslar) va boshqa bronlar hisobga olinadi (X-8).
            if (!await _availability.IsAvailableForAllAsync(nurse.Id, new[] { slot }, ct,
                    newIsHome: serviceType == BookingConstants.ServiceTypeHome))
            {
                return false;
            }

            // Faqat bron formasi orqali yuklangan va hali hech bir bronga biriktirilmagan kalit: boshqa
            // bronning (yoki bemor kartasining) retsept kalitini o'z broniga yozib olib bo'lmaydi.
            // Tranzaksiya ichida: bron yozilmasa, kalit ham "sarflanmaydi" (qayta urinsa bo'ladi).
            if (prescriptionKey is not null && !await _uow.ConsumePendingUploadAsync(prescriptionKey, ct))
            {
                uploadMissing = true;
                return false;
            }

            await _uow.Bookings.AddAsync(booking, ct);
            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (!created && uploadMissing)
        {
            AddError("Retsept fayli topilmadi yoki eskirgan. Faylni qaytadan yuklang.");
            return null;
        }

        if (!created)
        {
            AddError(tooMany
                ? $"Bu raqamda {BookingConstants.MaxOpenBookingsPerPhone} ta ochiq bron bor. Yangi bron uchun avvalgilaridan birini bekor qiling yoki klinikaga qo'ng'iroq qiling."
                : "Tanlangan hamshira bu vaqtda band. Boshqa vaqtni tanlang.");
            return null;
        }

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
            // Faqat bemor haqiqatda kelgan bronlar tushum: 'Yangi' (hali kelmagan) va bekor qilinganlar hisobga kirmaydi.
            .Where(b => b.BookingDate == dayText
                        && StatusIdConst.VisitedBookingStatuses.Contains(b.StatusId))
            .OrderBy(b => b.BookingTime)
            .ThenBy(b => b.Id)
            .Select(b => new BookingRevenueItemDto
            {
                BookingId = b.Id,
                FullName = b.FullName,
                ServiceType = b.ServiceType,
                TotalPrice = b.TotalPrice,
                HomeVisitFee = b.HomeVisitFee
            })
            .ToListAsync(ct);

        // Yo'l haqi bron yaratilgan paytda saqlangan; eski bronlarda (null) - joriy sozlamadan taxmin qilinadi.
        var homeVisitTotal = bookings
            .Where(b => b.ServiceType == BookingConstants.ServiceTypeHome)
            .Sum(b => b.HomeVisitFee ?? Math.Min(_pricing.HomeVisitFee, b.TotalPrice));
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

    public async Task<BookingDto?> UpdateStatusAsync(long id, int? statusId, bool allowAnyTransition = false, CancellationToken ct = default)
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
        if (!allowAnyTransition && booking.StatusId != newStatus
            && !(StatusIdConst.BookingTransitions.TryGetValue(booking.StatusId, out var next) && next.Contains(newStatus)))
        {
            AddError("Bron holatini bunday o'zgartirib bo'lmaydi (masalan, yakunlangan yoki bekor qilingan bron qayta ochilmaydi).");
            return null;
        }

        booking.StatusId = newStatus;
        booking.Status = (await _uow.EnumStatuses.GetByIdAsync(newStatus, ct))!;

        // Hamshira qancha ishlaganini hisoblash uchun bosqich vaqtlari (birinchi marta qo'yilgani saqlanadi)
        if (oldStatus != newStatus)
        {
            var now = ClinicClock.Now;
            if (newStatus == StatusIdConst.ACCEPTED) booking.ArrivedAt ??= now;
            else if (newStatus == StatusIdConst.EXECUTING) booking.StartedAt ??= now;
            else if (newStatus == StatusIdConst.FINISHED) booking.FinishedAt ??= now;
        }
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

            if (dto.FeedbackScore is null)
            {
                await _notifications.NotifyPhoneAsync(booking.Phone,
                    $"Hamshira {booking.Nurse?.FullName} xizmatini baholang:",
                    MedFlow.Application.MedFlowServis.FeedbackServices.FeedbackButtons.For(
                        MedFlow.Application.MedFlowServis.FeedbackServices.FeedbackButtons.BookingKind, booking.Id), ct);
            }
        }
        else if (oldStatus != newStatus && newStatus == StatusIdConst.CANCELED)
        {
            await _notifications.NotifyPhoneAsync(booking.Phone,
                $"❌ Bron #{booking.Id} ({booking.BookingDate} {booking.BookingTime}) bekor qilindi.", ct);
        }

        return dto;
    }

    public async Task<List<BookingMedicineDto>?> AddMedicineAsync(long bookingId, int medicineId, int quantity, bool allergyAcknowledged = false, CancellationToken ct = default)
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

        // Allergiya: mos kelsa - to'xtatamiz, hamshira tasdiqlasa (allergyAcknowledged) baribir beriladi
        if (!allergyAcknowledged)
        {
            var allergies = await FindBookingAllergiesAsync(booking.Phone, booking.FullName, ct);
            if (AllergyMatcher.FindConflict(allergies, medicine.Name, medicine.ActiveIngredient) is not null)
            {
                AddError($"{AllergyMatcher.ErrorPrefix} bemor kartasida \"{allergies}\" qayd etilgan - \"{medicine.Name}\" mos kelishi mumkin. " +
                         "Shifokor ko'rsatmasini tekshiring.");
                return null;
            }
        }

        // FEFO: eng yaqin muddatli, hali o'tmagan partiyadan. Muddati o'tgan partiya hech qachon berilmaydi.
        // Ikki hamshira bir vaqtda oxirgi donani bersa - partiya xmin'i ikkinchisini to'xtatadi (409).
        var takes = await _stock.TakeAsync(medicine, quantity, ct);
        if (takes is null)
        {
            var usable = await _stock.GetUsableQtyAsync(medicine.Id, ct);
            AddError(usable == 0 && medicine.StockQty > 0
                ? $"\"{medicine.Name}\" ning omborda turganlarining hammasi muddati o'tgan - berib bo'lmaydi."
                : $"Omborda \"{medicine.Name}\" yetarli emas (berish mumkin: {usable}).");
            return null;
        }

        // Har partiya alohida qator - qaysi partiya kimga berilgani aniq (dori chaqirib olinganda kerak)
        foreach (var take in takes)
        {
            await _uow.BookingMedicines.AddAsync(new BookingMedicine
            {
                BookingId = booking.Id,
                MedicineId = medicine.Id,
                BatchId = take.BatchId,
                NurseId = booking.NurseId,
                Quantity = take.Quantity,
                UnitPrice = medicine.Price,
                TotalPrice = medicine.Price * take.Quantity,
                IssuedAt = DateTimeOffset.UtcNow
            }, ct);
        }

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

        // Dori olib tashlansa bron jami summasi kamayadi. Agar mijoz allaqachon ko'proq to'lagan bo'lsa,
        // ortiqcha to'lov paydo bo'ladi va uni qaytarish yo'li yo'q - shuning uchun avval to'lovni tuzatish kerak.
        // To'lov qabul qilish bilan bir xil qulf: tekshiruv va o'chirish orasida yangi to'lov tushmaydi.
        string? error = null;
        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireRecordLockAsync(BookingMoneyLockScope, item.BookingId, ct);

            var paid = await _uow.BookingPayments.Query()
                .Where(p => p.BookingId == item.BookingId)
                .SumAsync(p => p.Amount, ct);
            var medicines = await _uow.BookingMedicines.Query()
                .Where(m => m.BookingId == item.BookingId)
                .SumAsync(m => m.TotalPrice, ct);
            var newGrandTotal = item.Booking.TotalPrice + medicines - item.TotalPrice;
            if (paid > newGrandTotal)
            {
                error = $"Bu bron uchun {Money(paid)} to'langan. Dorini olib tashlasangiz jami {Money(newGrandTotal)} bo'lib, " +
                        "mijoz ortiqcha to'lagan bo'lib qoladi. Avval ortiqcha to'lovni o'chiring (Admin).";
                return false;
            }

            // Ishlatilmagan dori o'zi olingan partiyaga qaytadi
            await _stock.ReturnAsync(item.Medicine, item.BatchId, item.Quantity, ct);
            _uow.BookingMedicines.Remove(item);
            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (error is not null)
        {
            AddError(error);
            return null;
        }

        return await LoadMedicinesAsync(item.BookingId, ct);
    }

    public async Task<long?> GetBookingIdOfMedicineAsync(long itemId, CancellationToken ct = default)
    {
        return await _uow.BookingMedicines.Query()
            .Where(m => m.Id == itemId)
            .Select(m => (long?)m.BookingId)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Bron puli (to'lov qabul qilish / dori olib tashlash) uchun yozuv qulfi nomi.</summary>
    private const string BookingMoneyLockScope = "booking-money";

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
        await FillFeedbackAsync(list.OfType<MedFlow.Application.MedFlowServis.FeedbackServices.IHaveBookingFeedback>(), ct);

        // Hamshira ko'radigan bron kartasida allergiya darhol ko'rinsin. Hamma bronlar uchun bitta so'rov
        // (ilgari har bron uchun alohida so'rov ketardi - 500 bronli ro'yxatda 500 ta so'rov).
        var dtos = list.OfType<BookingDto>().ToList();
        if (dtos.Count > 0)
        {
            var allergies = await BookingAllergyLookup.FindManyAsync(_uow, dtos.Select(d => (d.Phone, d.FullName)), ct);
            foreach (var dto in dtos)
            {
                dto.PatientAllergies = allergies.GetValueOrDefault(BookingAllergyLookup.Key(dto.Phone, dto.FullName));
            }
        }
    }

    private Task<string?> FindBookingAllergiesAsync(string? phone, string? fullName, CancellationToken ct)
        => BookingAllergyLookup.FindAsync(_uow, phone, fullName, ct);

    private async Task FillFeedbackAsync(IEnumerable<MedFlow.Application.MedFlowServis.FeedbackServices.IHaveBookingFeedback> bookings, CancellationToken ct)
    {
        var list = bookings.ToList();
        if (list.Count == 0) return;

        var ids = list.Select(b => (long?)b.Id).ToList();
        var feedbacks = await _uow.NurseFeedbacks.Query()
            .Where(f => ids.Contains(f.BookingId))
            .Select(f => new { f.BookingId, f.Score, f.Comment })
            .ToListAsync(ct);

        var byBooking = feedbacks.ToDictionary(f => f.BookingId!.Value);
        foreach (var booking in list)
        {
            if (byBooking.TryGetValue(booking.Id, out var f))
            {
                booking.FeedbackScore = f.Score;
                booking.FeedbackComment = f.Comment;
            }
        }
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

        // Qoldiqni o'qish, tekshirish va yozish bitta qulf ostida: ikki kassir (yoki ikki marta bosish)
        // bir vaqtda to'lov kiritsa, ikkinchisi birinchisi tugashini kutadi va yangi qoldiqni ko'radi.
        // Aks holda ikkalasi ham eski qoldiq bilan tekshiruvdan o'tib, ortiqcha pul yozilardi.
        string? error = null;
        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireRecordLockAsync(BookingMoneyLockScope, bookingId, ct);

            var booking = await LoadBronAsync(bookingId, ct);
            if (booking is null)
            {
                error = $"{nameof(Booking)} (Id={bookingId}) topilmadi.";
                return false;
            }

            if (booking.StatusId == StatusIdConst.CANCELED)
            {
                error = "Bekor qilingan bron uchun to'lov qabul qilinmaydi.";
                return false;
            }

            var remaining = booking.GrandTotal - booking.PaidTotal;
            if (remaining <= 0)
            {
                error = "Bu bron to'liq to'langan.";
                return false;
            }

            if (request.Amount > remaining)
            {
                error = $"Summa qarzdan ko'p. Qolgan to'lov: {Money(remaining)}.";
                return false;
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
            return true;
        }, ct);

        if (error is not null)
        {
            AddError(error);
            return null;
        }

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

    public async Task<CourseDto?> ConvertToCourseAsync(long bookingId, ConvertBookingToCourseRequest request, CancellationToken ct = default)
    {
        var booking = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null)
        {
            AddError($"{nameof(Booking)} (Id={bookingId}) topilmadi.");
            return null;
        }

        if (booking.ConvertedCourseId is not null)
        {
            AddError($"Bu bron allaqachon kursga aylantirilgan (kurs #{booking.ConvertedCourseId}).");
            return null;
        }

        // "Yangi" bron hali tasdiqlanmagan, bekor qilingani esa umuman kerak emas.
        if (booking.StatusId is not (StatusIdConst.ACCEPTED or StatusIdConst.EXECUTING or StatusIdConst.FINISHED))
        {
            AddError("Kursga faqat bemor kelgan (Kelgan / Jarayonda / Yakunlandi) bronni aylantirish mumkin.");
            return null;
        }

        // Retsept bron faylidan ko'chiriladi: kalit saqlangan bo'lishi kerak (eski Base64 emas).
        if (!BookingPrescription.IsStorageKey(booking.PrescriptionFile))
        {
            AddError("Bronda retsept yo'q. Kurs ochish uchun avval retseptni bronga yuklang.");
            return null;
        }

        var forms = PhoneNumberNormalizer.StorageForms(booking.Phone).Append(booking.Phone.Trim()).Distinct().ToArray();
        var name = booking.FullName.Trim();
        var isChild = string.Equals(booking.PatientType, "child", StringComparison.OrdinalIgnoreCase);

        // 1) bemor aniq ko'rsatilgan; 2) telefon (o'zi yoki ota-onasi) bo'yicha ism mos keladigan karta; 3) yangi karta.
        Patient? patient = null;
        if (request.PatientId is { } pid)
        {
            patient = await _uow.Patients.GetByIdAsync(pid, ct);
            if (patient is null)
            {
                AddError($"{nameof(Patient)} (Id={pid}) topilmadi.");
                return null;
            }
        }
        else
        {
            var candidates = await _uow.Patients.Query()
                .Include(p => p.Parent)
                .Where(p => (p.Phone != null && forms.Contains(p.Phone))
                            || (p.Parent != null && p.Parent.Phone != null && forms.Contains(p.Parent.Phone)))
                .ToListAsync(ct);
            patient = candidates.FirstOrDefault(p => string.Equals(p.FullName?.Trim(), name, StringComparison.OrdinalIgnoreCase));
        }

        if (patient is null)
        {
            if (request.BirthDate is not { } birth || DateOnly.FromDateTime(birth) >= ClinicClock.Today)
            {
                AddError("Bemor kartasi hali yo'q: yangi karta ochish uchun tug'ilgan sanani to'g'ri kiriting.");
                return null;
            }

            // Bola bemorning ota-onasi: shu raqam egasi bo'lgan katta bemor kartasi (bo'lsa).
            long? parentId = null;
            if (isChild)
            {
                parentId = await _uow.Patients.Query()
                    .Where(p => !p.IsChild && p.Phone != null && forms.Contains(p.Phone))
                    .Select(p => (long?)p.Id)
                    .FirstOrDefaultAsync(ct);
            }

            patient = new Patient
            {
                FullName = name,
                BirthDate = request.BirthDate!.Value.Date,
                Phone = PhoneNumberNormalizer.Normalize(booking.Phone),
                IsChild = isChild,
                ParentId = parentId,
                Allergies = string.IsNullOrWhiteSpace(request.Allergies) ? null : request.Allergies.Trim(),
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _uow.Patients.AddAsync(patient, ct);
            await _uow.SaveChangesAsync(ct);
        }

        // Shu fayl uchun retsept allaqachon ochilgan bo'lsa (oldingi urinish yarim qolgan) - qayta yaratilmaydi.
        var prescription = await _uow.Prescriptions.Query()
            .FirstOrDefaultAsync(p => p.PatientId == patient.Id && p.FileUrl == booking.PrescriptionFile, ct);
        if (prescription is null)
        {
            prescription = new Prescription
            {
                PatientId = patient.Id,
                FileUrl = booking.PrescriptionFile,
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _uow.Prescriptions.AddAsync(prescription, ct);
        }

        // Bron hamshirasi retseptni ko'rgan - tasdiqlangan deb belgilanadi.
        prescription.VerifiedByNurseId ??= booking.NurseId;
        prescription.VerifiedAt ??= DateTimeOffset.UtcNow;
        await _uow.SaveChangesAsync(ct);

        var isHome = string.Equals(booking.ServiceType, "home", StringComparison.OrdinalIgnoreCase);
        var course = await _courses.CreateAsync(new CreateCourseRequest
        {
            PatientId = patient.Id,
            PrescriptionId = prescription.Id,
            ServiceTypeId = request.ServiceTypeId,
            LocationType = isHome ? Domain.Enums.LocationType.Home : Domain.Enums.LocationType.Clinic,
            Address = isHome ? booking.Address : null,
            DurationDays = request.DurationDays,
            TimesPerDay = request.TimesPerDay,
            PreferredTimes = request.PreferredTimes,
            StartDate = request.StartDate,
            DesiredNurseGender = null,
            AssignmentMode = Domain.Enums.AssignmentMode.Manual,
            RequestedNurseId = booking.NurseId
        }, ct: ct);

        if (!_courses.IsValid || course is null)
        {
            CombineStatuses(_courses);
            return null;
        }

        booking.PatientId = patient.Id;
        booking.ConvertedCourseId = course.Id;
        _uow.Bookings.Update(booking);
        await _uow.SaveChangesAsync(ct);

        // Bron yakunlanadi (bemorga chek ketadi); dashboard bronni ham, kursni ham ikki marta sanamaydi.
        if (booking.StatusId != StatusIdConst.FINISHED)
        {
            await UpdateStatusAsync(booking.Id, StatusIdConst.FINISHED, allowAnyTransition: true, ct: ct);
        }

        return course;
    }

    public async Task<GetListBronDto?> PatientRescheduleAsync(long bookingId, PatientRescheduleRequest request, long userId, CancellationToken ct = default)
    {
        var booking = await LoadOwnBookingAsync(bookingId, userId, ct);
        if (booking is null) return null;

        if (PatientChangeProblem(booking) is { } problem)
        {
            AddError(problem);
            return null;
        }

        if (!DateOnly.TryParseExact(request.BookingDate?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || !TimeOnly.TryParseExact(request.BookingTime?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            AddError("Yangi kun va vaqtni to'g'ri tanlang.");
            return null;
        }

        var slot = new DateTimeOffset(date.ToDateTime(time), TimeSpan.Zero);
        if (slot <= ClinicClock.Now)
        {
            AddError("O'tib ketgan vaqtga ko'chirib bo'lmaydi. Kelgusi vaqtni tanlang.");
            return null;
        }

        var newDate = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var newTime = time.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (newDate == booking.BookingDate && newTime == booking.BookingTime)
        {
            AddError("Yangi vaqt avvalgisi bilan bir xil.");
            return null;
        }

        // Hamshira o'zgarmaydi - uning ish jadvali va bandligi tekshiriladi (shu bronning o'zi hisobga olinmaydi)
        if (await _availability.GetWorkTimeProblemAsync(booking.NurseId, new[] { slot }, ct) is { } workProblem)
        {
            AddError(workProblem);
            return null;
        }

        if (!await _availability.IsAvailableForAllAsync(booking.NurseId, new[] { slot }, ct,
                newIsHome: booking.ServiceType == BookingConstants.ServiceTypeHome, excludeBookingId: booking.Id))
        {
            AddError("Hamshira bu vaqtda band. Boshqa vaqtni tanlang.");
            return null;
        }

        var old = $"{booking.BookingDate} {booking.BookingTime}";
        booking.BookingDate = newDate;
        booking.BookingTime = newTime;
        booking.ReminderSentAt = null; // yangi vaqt uchun eslatma qaytadan
        _uow.Bookings.Update(booking);
        await _uow.SaveChangesAsync(ct);

        await _notifications.NotifyPhoneAsync(booking.Phone,
            $"🔁 Bron #{booking.Id} ko'chirildi: {old} → {newDate} {newTime}", ct);
        await _notifications.NotifyNurseAsync(booking.NurseId,
            $"🔁 Bemor {booking.FullName} bron #{booking.Id} ni ko'chirdi: {old} → {newDate} {newTime}", ct);

        return await LoadBronAsync(booking.Id, ct);
    }

    public async Task<GetListBronDto?> PatientCancelAsync(long bookingId, long userId, CancellationToken ct = default)
    {
        var booking = await LoadOwnBookingAsync(bookingId, userId, ct);
        if (booking is null) return null;

        if (PatientChangeProblem(booking) is { } problem)
        {
            AddError(problem);
            return null;
        }

        await CancelByPatientAsync(booking, ct);
        return await LoadBronAsync(booking.Id, ct);
    }

    public async Task<string> PatientCancelFromTelegramAsync(long bookingId, long chatId, CancellationToken ct = default)
    {
        var chatPhone = await _uow.TelegramLinks.Query()
            .Where(l => l.ChatId == chatId)
            .Select(l => l.PhoneNumber)
            .FirstOrDefaultAsync(ct);

        var booking = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        if (booking is null || !PhoneNumberNormalizer.SameNumber(chatPhone, booking.Phone))
        {
            return "Bron topilmadi.";
        }

        if (booking.StatusId == StatusIdConst.CANCELED)
        {
            return "Bron allaqachon bekor qilingan.";
        }

        if (PatientChangeProblem(booking) is { } problem)
        {
            return "❌ " + problem;
        }

        await CancelByPatientAsync(booking, ct, notifyPatient: false);
        return $"✅ Bron #{booking.Id} ({booking.BookingDate} {booking.BookingTime}) bekor qilindi.";
    }

    /// <summary>Bron egasi (telefon raqami bo'yicha) bo'lmasa - xato.</summary>
    private async Task<Booking?> LoadOwnBookingAsync(long bookingId, long userId, CancellationToken ct)
    {
        var booking = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);
        var userPhone = await _uow.Users.Query().Where(u => u.Id == userId).Select(u => u.PhoneNumber).FirstOrDefaultAsync(ct);

        if (booking is null || !PhoneNumberNormalizer.SameNumber(userPhone, booking.Phone))
        {
            AddError($"Bron (Id={bookingId}) topilmadi.");
            return null;
        }

        return booking;
    }

    /// <summary>Bemor faqat hali boshlanmagan ("Yangi") bronni, kamida N daqiqa oldin o'zgartira oladi.</summary>
    private static string? PatientChangeProblem(Booking booking)
    {
        if (booking.StatusId != StatusIdConst.CREATED)
        {
            return "Faqat hali boshlanmagan bronni o'zgartirish mumkin.";
        }

        if (DateOnly.TryParseExact(booking.BookingDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && TimeOnly.TryParseExact(booking.BookingTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            var start = new DateTimeOffset(date.ToDateTime(time), TimeSpan.Zero);
            if (start - ClinicClock.Now < TimeSpan.FromMinutes(SchedulingConstants.MinPatientChangeNoticeMinutes))
            {
                return $"Bronni kamida {SchedulingConstants.MinPatientChangeNoticeMinutes} daqiqa oldin o'zgartirish mumkin. Klinikaga qo'ng'iroq qiling.";
            }
        }

        return null;
    }

    private async Task CancelByPatientAsync(Booking booking, CancellationToken ct, bool notifyPatient = true)
    {
        booking.StatusId = StatusIdConst.CANCELED;
        _uow.Bookings.Update(booking);
        await _uow.SaveChangesAsync(ct);

        if (notifyPatient)
        {
            await _notifications.NotifyPhoneAsync(booking.Phone,
                $"❌ Bron #{booking.Id} ({booking.BookingDate} {booking.BookingTime}) bekor qilindi.", ct);
        }

        await _notifications.NotifyNurseAsync(booking.NurseId,
            $"❌ Bemor {booking.FullName} bron #{booking.Id} ({booking.BookingDate} {booking.BookingTime}) ni bekor qildi.", ct);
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

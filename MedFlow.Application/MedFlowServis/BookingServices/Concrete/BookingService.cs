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

public partial class BookingService : StatusGenericHandler, IBookingService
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

        // Oila a'zosi tanlangan bo'lsa - ism va toifa kartadan: bola uchun pediatriya hamshirasi kerak,
        // bu formadagi tugmaga emas, tug'ilgan sanaga qarab aniqlanadi.
        Patient? member = null;
        if (request.PatientId is { } memberId)
        {
            member = await _uow.Patients.GetByIdAsync(memberId, ct);
            if (member is null)
            {
                AddError("Tanlangan bemor kartasi topilmadi.");
                return null;
            }

            fullName = member.FullName;
            patientType = member.IsMinorOn(bookingDate) ? BookingConstants.PatientTypeChild : BookingConstants.PatientTypeAdult;
        }

        // Bron vaqti mahalliy "devor soati" sifatida saqlanadi (ClinicClock).
        var slot = new DateTimeOffset(bookingDate.ToDateTime(bookingTime), TimeSpan.Zero);
        if (slot <= ClinicClock.Now)
        {
            AddError("O'tib ketgan vaqtga bron qilib bo'lmaydi. Kelgusi vaqtni tanlang.");
            return null;
        }

        var isHome = serviceType == BookingConstants.ServiceTypeHome;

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

        // Hamshira: bemor tanlagan bo'lsa - faqat o'sha; tanlamagan bo'lsa - shu vaqtda bo'sh, mos
        // hamshiralar (o'sha kuni eng kam bandi birinchi). Birinchisini boshqa bemor band qilib ulgursa,
        // navbatdagisi sinab ko'riladi.
        var autoAssign = request.NurseId is null or 0;
        List<Nurse> nursesToTry;
        if (!autoAssign)
        {
            var chosen = await _uow.Nurses.GetByIdAsync(request.NurseId!.Value, ct);
            if (chosen is null)
            {
                AddError($"{nameof(Nurse)} (Id={request.NurseId}) topilmadi.");
                return null;
            }

            if (!chosen.IsActive)
            {
                AddError("Tanlangan hamshira hozircha faol emas. Boshqa hamshirani tanlang.");
                return null;
            }

            // Ish jadvali/ta'til - aniq sabab bilan ("hamshira shu kuni ta'tilda", "ish vaqti 09:00-18:00")
            if (await _availability.GetWorkTimeProblemAsync(chosen.Id, new[] { slot }, ct) is { } workProblem)
            {
                AddError(workProblem);
                return null;
            }

            // Bron yaratishdan oldin hamshira shu vaqtda bo'sh ekaniga ishonch hosil qilamiz:
            // mavjud seanslar (kurslar) va boshqa bronlar hisobga olinadi (X-8).
            if (!await _availability.IsAvailableForAllAsync(chosen.Id, new[] { slot }, ct, newIsHome: isHome))
            {
                AddError("Tanlangan hamshira bu vaqtda band. Boshqa vaqtni tanlang.");
                return null;
            }

            nursesToTry = new List<Nurse> { chosen };
        }
        else
        {
            var requiredType = NurseTypeFor(patientType);
            var free = await _availability.FindFreeNursesAsync(requiredType, request.NurseGender, slot, isHome, ct: ct);
            if (free.Count == 0)
            {
                AddError(await NoFreeNurseMessageAsync(requiredType, request.NurseGender, slot, isHome, ct));
                return null;
            }

            var freeIds = free.Select(f => f.Id).ToList();
            var byId = await _uow.Nurses.Query().Where(n => freeIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id, ct);
            nursesToTry = freeIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        }

        // Bron 'Yangi' (CREATED) holatida qoladi: ilgari darhol 'Jarayonda' (EXECUTING) ga o'tkazilardi va
        // hali kelmagan bemor tushum hisobotida ham, "oxirgi tashrif" sanasida ham hisoblanib ketardi.
        // Bandlik tekshiruvi va yozish bitta qulf ostida: ikki kishi bir vaqtni parallel band qila olmaydi.
        // Bron telefon tasdig'isiz qabul qilinadi, shuning uchun bitta raqamga bir vaqtda ochiq bronlar soni
        // cheklanadi: hamshira jadvalini bitta raqam bilan to'ldirib tashlab bo'lmasin.
        var phoneForms = PhoneNumberNormalizer.StorageForms(phone).Append(phone).Distinct().ToArray();
        var today = ClinicClock.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var tooMany = false;
        var uploadMissing = false;
        Booking? booking = null;
        Nurse? nurse = null;

        foreach (var candidate in nursesToTry)
        {
            var visitPrice = candidate.PricePerVisit > 0 ? candidate.PricePerVisit : _pricing.DefaultNurseVisitPrice;
            var homeVisitFee = isHome ? _pricing.HomeVisitFee : 0m;

            var draft = new Booking
            {
                FullName = fullName,
                Phone = phone,
                PatientType = patientType,
                ServiceType = serviceType,
                Address = isHome ? address : null,
                Landmark = isHome
                    ? (string.IsNullOrWhiteSpace(request.Landmark) ? null : request.Landmark.Trim())
                    : null,
                NurseId = candidate.Id,
                PatientId = member?.Id,
                BookingDate = bookingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                BookingTime = bookingTime.ToString("HH:mm", CultureInfo.InvariantCulture),
                // Faqat UploadPrescription qaytargan fayl kaliti. Base64 endi bazaga yozilmaydi.
                PrescriptionFile = prescriptionKey,
                StatusId = StatusIdConst.CREATED,
                TotalPrice = visitPrice + homeVisitFee,
                HomeVisitFee = homeVisitFee,
                CreatedAt = DateTimeOffset.UtcNow,
                // Shu paytdan hamshirada "Qabul qildim" uchun 10 daqiqa bor
                NurseAssignedAt = DateTimeOffset.UtcNow
            };

            var created = await _uow.ExecuteInTransactionAsync(async () =>
            {
                await _uow.AcquireNurseScheduleLockAsync(candidate.Id, ct);
                // Bitta raqam bilan bir vaqtda turli hamshiralarga yuborilgan bronlar ochiq bronlar chegarasini
                // birga aylanib o'tmasin. Qulf doim hamshira qulfidan keyin olinadi (deadlock bo'lmaydi).
                await _uow.AcquireRecordLockAsync("booking-phone", long.Parse(phone.TrimStart('+')), ct);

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
                if (!await _availability.IsAvailableForAllAsync(candidate.Id, new[] { slot }, ct, newIsHome: isHome))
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

                await _uow.Bookings.AddAsync(draft, ct);
                await _uow.SaveChangesAsync(ct);
                return true;
            }, ct);

            if (created)
            {
                booking = draft;
                nurse = candidate;
                break;
            }

            if (tooMany || uploadMissing)
            {
                break;
            }
        }

        if (booking is null || nurse is null)
        {
            if (uploadMissing)
            {
                AddError("Retsept fayli topilmadi yoki eskirgan. Faylni qaytadan yuklang.");
            }
            else if (tooMany)
            {
                AddError($"Bu raqamda {BookingConstants.MaxOpenBookingsPerPhone} ta ochiq bron bor. Yangi bron uchun avvalgilaridan birini bekor qiling yoki klinikaga qo'ng'iroq qiling.");
            }
            else if (autoAssign)
            {
                AddError(await NoFreeNurseMessageAsync(NurseTypeFor(patientType), request.NurseGender, slot, isHome, ct));
            }
            else
            {
                AddError("Tanlangan hamshira bu vaqtda band. Boshqa vaqtni tanlang.");
            }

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
        await NotifyNurseAssignedAsync(booking, nurse.Id, place, ct);

        return EntityProjection<Booking, BookingDto>.Map(booking);
    }

    public async Task<List<BookingDto>> ListAsync(int? nurseId = null, bool includeDeleted = false, CancellationToken ct = default)
    {
        var query = _uow.Bookings.Query().Where(b => includeDeleted || !b.IsDeleted);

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
            // Hamshira bron ustida ishlay boshlagan bo'lsa, "Qabul qildim"ni bosmagan bo'lsa ham qabul qilgan hisoblanadi
            if (newStatus is StatusIdConst.ACCEPTED or StatusIdConst.EXECUTING or StatusIdConst.FINISHED)
            {
                booking.NurseConfirmedAt ??= DateTimeOffset.UtcNow;
            }

            if (newStatus == StatusIdConst.ACCEPTED) booking.ArrivedAt ??= now;
            else if (newStatus == StatusIdConst.EXECUTING) booking.StartedAt ??= now;
            else if (newStatus == StatusIdConst.FINISHED) booking.FinishedAt ??= now;
        }
        _uow.Bookings.Update(booking);
        await _uow.SaveChangesAsync(ct);

        var dto = await MapWithMedicinesAsync(booking, ct);

        if (oldStatus != newStatus && newStatus == StatusIdConst.FINISHED)
        {
            // Tashrif yakunlandi - bemor, hamshira va adminlarga chek: xizmat + dorilar (bir xil dorilar bitta qatorda)
            var lines = dto.Medicines
                .GroupBy(m => new { m.MedicineName, m.UnitPrice })
                .Select(g => $"• {g.Key.MedicineName} {Money(g.Key.UnitPrice)} ({g.Sum(x => x.Quantity)} dona) = {Money(g.Sum(x => x.TotalPrice))}");
            var medicines = dto.Medicines.Count > 0
                ? "Dorilar:\n" + string.Join("\n", lines) + $"\nDorilar jami: {Money(dto.MedicinesTotal)}\n"
                : string.Empty;
            var title = $"🧾 Chek (bron #{booking.Id}, {booking.BookingDate} {booking.BookingTime})\n";
            var amounts = $"Hamshiralik xizmati: {Money(dto.TotalPrice)}\n{medicines}" +
                          $"Jami to'lov: {Money(dto.GrandTotal)}";
            // Xodimlarga - kimning cheki ekani ham ko'rinsin
            var staffReceipt = $"{title}Bemor: {booking.FullName}\nTel: {booking.Phone}\n" +
                               $"Hamshira: {booking.Nurse?.FullName}\n{amounts}";
            var toAdmin = await _notifications.NotifyAdminsAsync(staffReceipt, ct);

            // Bemor yoki hamshira raqami adminning o'ziniki bo'lsa, unga admin cheki yetdi - ikkinchisi yuborilmaydi
            var patientIsAdmin = toAdmin && await _notifications.IsAdminChatAsync(booking.Phone, ct);
            var nurseIsAdmin = toAdmin && await _notifications.IsAdminChatAsync(booking.Nurse?.Phone, ct);
            var toPatient = patientIsAdmin
                || await _notifications.NotifyPhoneAsync(booking.Phone, $"{title}{amounts}\nSog'ayib keting! MedFlow", ct);
            var toNurse = nurseIsAdmin || await _notifications.NotifyNurseAsync(booking.NurseId, staffReceipt, ct);

            // Admin panelda "Chek yuborildi" belgisi uchun
            await _uow.Bookings.Query()
                .Where(b => b.Id == booking.Id)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(b => b.ReceiptSentToPatient, toPatient)
                    .SetProperty(b => b.ReceiptSentToNurse, toNurse)
                    .SetProperty(b => b.ReceiptSentToAdmin, toAdmin), ct);
            dto.ReceiptSentToPatient = toPatient;
            dto.ReceiptSentToNurse = toNurse;
            dto.ReceiptSentToAdmin = toAdmin;

            if (dto.FeedbackScore is null && !patientIsAdmin)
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
            var allergies = await BookingAllergyLookup.FindManyAsync(_uow, dtos.Select(d => ((string?)d.Phone, (string?)d.FullName)), ct);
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
            .OrderBy(p => p.ReceivedAt).ThenBy(p => p.Id)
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
}

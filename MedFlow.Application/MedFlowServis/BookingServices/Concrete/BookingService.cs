using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

public class BookingService : StatusGenericHandler, IBookingService
{
    private readonly IUnitOfWork _uow;
    private readonly INurseAvailabilityService _availability;

    public BookingService(IUnitOfWork uow, INurseAvailabilityService availability)
    {
        _uow = uow;
        _availability = availability;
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

        // Bron yaratishdan oldin hamshira shu vaqtda bo'sh ekaniga ishonch hosil qilamiz:
        // mavjud seanslar (kurslar) va boshqa bronlar hisobga olinadi (X-8).
        if (!await _availability.IsAvailableForAllAsync(nurse.Id, new[] { slot }, ct))
        {
            AddError("Tanlangan hamshira bu vaqtda band. Boshqa vaqtni tanlang.");
            return null;
        }

        var visitPrice = nurse.PricePerVisit > 0 ? nurse.PricePerVisit : BookingConstants.DefaultNurseVisitPrice;
        var totalPrice = visitPrice + (serviceType == BookingConstants.ServiceTypeHome ? BookingConstants.HomeVisitFee : 0m);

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
            PrescriptionFile = string.IsNullOrWhiteSpace(request.PrescriptionFile) ? null : request.PrescriptionFile.Trim(),
            PrescriptionUrl = string.IsNullOrWhiteSpace(request.PrescriptionUrl) ? null : request.PrescriptionUrl,
            StatusId = StatusIdConst.CREATED,
            TotalPrice = totalPrice,
            CreatedAt = DateTimeOffset.UtcNow
        };

        // Tartib: bron avval CREATED bilan yoziladi, saqlanib bo'lgach EXECUTING'ga o'tadi.
        // Ikkala qadam bitta tranzaksiyada - yarim holat (faqat CREATED) qolib ketmaydi.
        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.Bookings.AddAsync(booking, ct);
            await _uow.SaveChangesAsync(ct);

            booking.StatusId = StatusIdConst.EXECUTING;
            return await _uow.SaveChangesAsync(ct);
        }, ct);

        booking.Nurse = nurse;
        booking.Status = (await _uow.EnumStatuses.GetByIdAsync(booking.StatusId, ct))!;
        return EntityProjection<Booking, BookingDto>.Map(booking);
    }

    public async Task<List<BookingDto>> ListAsync(int? nurseId = null, CancellationToken ct = default)
    {
        var query = _uow.Bookings.Query().Where(b => !b.IsDeleted);

        if (nurseId is { } id)
        {
            query = query.Where(b => b.NurseId == id);
        }

        return await query
            .OrderByDescending(b => b.CreatedAt)
            .ProjectTo<BookingDto>()
            .ToListAsync(ct);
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

        return await query
            .OrderByDescending(b => b.CreatedAt)
            .ProjectTo<GetListBronDto>()
            .ToListAsync(ct);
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
            .Sum(b => Math.Min(BookingConstants.HomeVisitFee, b.TotalPrice));
        var total = bookings.Sum(b => b.TotalPrice);

        return new BookingRevenueDto
        {
            ServiceTotal = total - homeVisitTotal,
            HomeVisitTotal = homeVisitTotal,
            Total = total,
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

        return EntityProjection<Booking, BookingDto>.Map(booking);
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

        booking.StatusId = newStatus;
        booking.Status = (await _uow.EnumStatuses.GetByIdAsync(newStatus, ct))!;
        _uow.Bookings.Update(booking);
        await _uow.SaveChangesAsync(ct);

        return EntityProjection<Booking, BookingDto>.Map(booking);
    }
}

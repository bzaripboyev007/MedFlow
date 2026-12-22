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

/// <summary>Bemorning o'zi bajaradigan amallar: vaqtni ko'chirish, bekor qilish (sayt va Telegram).</summary>
public partial class BookingService
{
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

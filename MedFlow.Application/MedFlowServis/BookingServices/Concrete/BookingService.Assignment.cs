#nullable enable
using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.MedFlowServis.BookingServices.Concrete;

/// <summary>
/// Hamshira biriktirish: "Qabul qildim", 10 daqiqada javob bo'lmasa boshqa hamshiraga o'tkazish
/// va admin bronni sabab bilan boshqa hamshiraga o'tkazishi.
/// </summary>
public partial class BookingService
{
    /// <summary>Bron yozuvi uchun qulf: "Qabul qildim", avtomatik va qo'lda o'tkazish bir-biriga xalal bermasin.</summary>
    private const string BookingAssignLockScope = "booking-assign";

    private static NurseType NurseTypeFor(string patientType) =>
        patientType == BookingConstants.PatientTypeChild ? NurseType.Pediatric : NurseType.Adult;

    private static IReadOnlyList<IReadOnlyList<NotificationButton>> AcceptButtons(long bookingId) =>
        new[] { new[] { new NotificationButton("✅ Qabul qildim", $"{TelegramActions.NurseAcceptBooking}:{bookingId}") } };

    private static string Place(Booking booking) =>
        booking.ServiceType == BookingConstants.ServiceTypeHome ? $"Uyga: {booking.Address}" : "Klinikada";

    /// <summary>Bo'sh hamshira yo'q: sababi va shu tur/jinsdagi hamshiraning eng yaqin bo'sh vaqtlari.</summary>
    private async Task<string> NoFreeNurseMessageAsync(NurseType type, Gender? gender, DateTimeOffset slot, bool isHome, CancellationToken ct)
    {
        var times = await _availability.SuggestFreeTimesAsync(type, gender, slot, isHome, ct: ct);
        if (times.Count == 0)
        {
            return "Bu vaqtda mos bo'sh hamshira yo'q. Yaqin 7 kunda ham bo'sh vaqt topilmadi - klinikaga qo'ng'iroq qiling.";
        }

        var list = string.Join(", ", times.Select(t => t.ToString("dd.MM HH:mm", CultureInfo.InvariantCulture)));
        return $"Bu vaqtda mos bo'sh hamshira yo'q. Eng yaqin bo'sh vaqtlar: {list}.";
    }

    /// <summary>Faqat biriktirilgan hamshiraga: yangi bron va "Qabul qildim" tugmasi.</summary>
    private Task NotifyNurseAssignedAsync(Booking booking, int nurseId, string place, CancellationToken ct) =>
        _notifications.NotifyNurseAsync(nurseId,
            $"🆕 Yangi bron #{booking.Id}: {booking.FullName}, {booking.BookingDate} {booking.BookingTime}, {place}. Tel: {booking.Phone}\n" +
            $"{BookingConstants.NurseConfirmTimeoutMinutes} daqiqa ichida \"Qabul qildim\" tugmasini bosing, aks holda bron boshqa hamshiraga o'tadi.",
            AcceptButtons(booking.Id), ct);

    public async Task<BookingDto?> NurseConfirmAsync(long bookingId, int nurseId, CancellationToken ct = default)
    {
        string? error = null;
        var firstTime = false;

        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireRecordLockAsync(BookingAssignLockScope, bookingId, ct);
            var booking = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);

            if (booking is null)
            {
                error = "Bron topilmadi.";
                return false;
            }

            // Bron boshqa hamshiraga o'tkazilgan bo'lsa, eski hamshira uni endi qabul qila olmaydi
            if (booking.NurseId != nurseId)
            {
                error = "Bu bron sizga biriktirilmagan (boshqa hamshiraga o'tkazilgan bo'lishi mumkin).";
                return false;
            }

            if (!StatusIdConst.ActiveBookingStatuses.Contains(booking.StatusId))
            {
                error = "Bron bekor qilingan yoki yakunlangan.";
                return false;
            }

            if (booking.NurseConfirmedAt is not null)
            {
                return true; // ikkinchi bosish - hech narsa o'zgarmaydi
            }

            booking.NurseConfirmedAt = DateTimeOffset.UtcNow;
            _uow.Bookings.Update(booking);
            await _uow.SaveChangesAsync(ct);
            firstTime = true;
            return true;
        }, ct);

        if (error is not null)
        {
            AddError(error);
            return null;
        }

        var dto = await GetByIdAsync(bookingId, ct);
        if (firstTime && dto is not null)
        {
            await _notifications.NotifyPhoneAsync(dto.Phone,
                $"👩‍⚕️ Hamshira {dto.NurseName} bron #{dto.Id} ({dto.BookingDate} {dto.BookingTime}) ni qabul qildi.", ct);
        }

        return dto;
    }

    public async Task<string> NurseConfirmFromTelegramAsync(long bookingId, long chatId, CancellationToken ct = default)
    {
        // Tugmani bosgan chat -> unga bog'langan telefon -> shu telefondagi faol hamshira. Xabar boshqa
        // chatga yuborilgan (forward qilingan) bo'lsa ham, faqat bronning o'z hamshirasi qabul qila oladi.
        var chatPhone = await _uow.TelegramLinks.Query()
            .Where(l => l.ChatId == chatId)
            .Select(l => l.PhoneNumber)
            .FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(chatPhone))
        {
            return "Bron topilmadi.";
        }

        var phoneForms = PhoneNumberNormalizer.StorageForms(chatPhone).Append(chatPhone).Distinct().ToArray();
        var nurseIds = await _uow.Nurses.Query()
            .Where(n => n.IsActive && phoneForms.Contains(n.Phone))
            .Select(n => n.Id)
            .ToListAsync(ct);
        var bookingNurseId = await _uow.Bookings.Query()
            .Where(b => b.Id == bookingId && !b.IsDeleted)
            .Select(b => (int?)b.NurseId)
            .FirstOrDefaultAsync(ct);

        if (bookingNurseId is null || nurseIds.Count == 0)
        {
            return "Bron topilmadi.";
        }

        var nurseId = nurseIds.Contains(bookingNurseId.Value) ? bookingNurseId.Value : nurseIds[0];
        var dto = await NurseConfirmAsync(bookingId, nurseId, ct);
        if (dto is null)
        {
            return "❌ " + (Errors.Select(e => e.ErrorResult.ErrorMessage).FirstOrDefault() ?? "Qabul qilib bo'lmadi.");
        }

        return $"✅ Bron #{dto.Id} ({dto.BookingDate} {dto.BookingTime}) qabul qilindi.";
    }

    public async Task<BookingDto?> ReassignAsync(long bookingId, int newNurseId, string? reason, CancellationToken ct = default)
    {
        var why = reason?.Trim() ?? string.Empty;
        if (why.Length < 3)
        {
            AddError("Boshqa hamshiraga o'tkazish sababini yozing.");
            return null;
        }

        if (why.Length > 500)
        {
            AddError("Sabab juda uzun (500 belgigacha).");
            return null;
        }

        var newNurse = await _uow.Nurses.GetByIdAsync(newNurseId, ct);
        if (newNurse is null || !newNurse.IsActive)
        {
            AddError("Tanlangan hamshira topilmadi yoki faol emas.");
            return null;
        }

        string? error = null;
        int oldNurseId = 0;
        Booking? updated = null;

        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireNurseScheduleLockAsync(newNurseId, ct);
            await _uow.AcquireRecordLockAsync(BookingAssignLockScope, bookingId, ct);
            var booking = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId && !b.IsDeleted, ct);

            if (booking is null)
            {
                error = "Bron topilmadi.";
                return false;
            }

            if (!StatusIdConst.ActiveBookingStatuses.Contains(booking.StatusId))
            {
                error = "Yakunlangan yoki bekor qilingan bronni boshqa hamshiraga o'tkazib bo'lmaydi.";
                return false;
            }

            if (booking.NurseId == newNurseId)
            {
                error = "Bron allaqachon shu hamshiraga biriktirilgan.";
                return false;
            }

            if (newNurse.Type != NurseTypeFor(booking.PatientType))
            {
                error = booking.PatientType == BookingConstants.PatientTypeChild
                    ? "Bola uchun pediatriya hamshirasini tanlang."
                    : "Kattalar uchun kattalar hamshirasini tanlang.";
                return false;
            }

            if (!TryGetSlot(booking, out var slot))
            {
                error = "Bron vaqti noto'g'ri yozilgan.";
                return false;
            }

            var isHome = booking.ServiceType == BookingConstants.ServiceTypeHome;
            if (!await _availability.IsAvailableForAllAsync(newNurseId, new[] { slot }, ct, newIsHome: isHome, excludeBookingId: booking.Id))
            {
                error = "Tanlangan hamshira bu vaqtda band yoki ishlamaydi.";
                return false;
            }

            oldNurseId = booking.NurseId;
            booking.NurseId = newNurseId;
            booking.NurseAssignedAt = DateTimeOffset.UtcNow;
            booking.NurseConfirmedAt = null;
            booking.AssignAlertSentAt = null;
            booking.ReassignReason = why;
            _uow.Bookings.Update(booking);
            await _uow.SaveChangesAsync(ct);
            updated = booking;
            return true;
        }, ct);

        if (error is not null || updated is null)
        {
            AddError(error ?? "Bronni o'tkazib bo'lmadi.");
            return null;
        }

        await _notifications.NotifyNurseAsync(oldNurseId,
            $"↪️ Bron #{updated.Id} ({updated.BookingDate} {updated.BookingTime}) boshqa hamshiraga o'tkazildi.", ct);
        await NotifyNurseAssignedAsync(updated, newNurseId, Place(updated), ct);
        await _notifications.NotifyPhoneAsync(updated.Phone,
            $"ℹ️ Bron #{updated.Id} ({updated.BookingDate} {updated.BookingTime}) uchun hamshira almashtirildi: {newNurse.FullName}.", ct);

        return await GetByIdAsync(bookingId, ct);
    }

    public async Task<int> ReassignUnconfirmedAsync(CancellationToken ct = default)
    {
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-BookingConstants.NurseConfirmTimeoutMinutes);
        var dueIds = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.StatusId == StatusIdConst.CREATED
                        && b.NurseAssignedAt != null && b.NurseAssignedAt <= cutoff
                        && b.NurseConfirmedAt == null && b.AssignAlertSentAt == null)
            .OrderBy(b => b.NurseAssignedAt)
            .Select(b => b.Id)
            .Take(50)
            .ToListAsync(ct);

        var moved = 0;
        foreach (var id in dueIds)
        {
            if (await ReassignOneUnconfirmedAsync(id, cutoff, ct))
            {
                moved++;
            }
        }

        return moved;
    }

    /// <summary>
    /// Bitta tasdiqlanmagan bronni boshqa bo'sh hamshiraga o'tkazadi. Hech kim bo'sh bo'lmasa - adminga
    /// bir marta xabar beradi. Qaytaradi - bron o'tkazildimi.
    /// </summary>
    private async Task<bool> ReassignOneUnconfirmedAsync(long bookingId, DateTimeOffset cutoff, CancellationToken ct)
    {
        var booking = await _uow.Bookings.Query().AsNoTracking()
            .Include(b => b.Nurse)
            .FirstOrDefaultAsync(b => b.Id == bookingId, ct);
        if (booking is null || !TryGetSlot(booking, out var slot))
        {
            return false;
        }

        var oldNurseId = booking.NurseId;
        var skipped = ParseIds(booking.SkippedNurseIds);
        skipped.Add(oldNurseId);
        var isHome = booking.ServiceType == BookingConstants.ServiceTypeHome;

        // Bemor so'ragan jins saqlanadi: oldingi hamshira qaysi jinsda bo'lsa, yangisi ham shunday
        var candidates = slot > ClinicClock.Now
            ? await _availability.FindFreeNursesAsync(NurseTypeFor(booking.PatientType), booking.Nurse?.Gender, slot, isHome, skipped, ct)
            : new List<NurseAvailabilityServices.Concrete.FreeNurse>();

        foreach (var candidate in candidates)
        {
            var done = await _uow.ExecuteInTransactionAsync(async () =>
            {
                await _uow.AcquireNurseScheduleLockAsync(candidate.Id, ct);
                await _uow.AcquireRecordLockAsync(BookingAssignLockScope, bookingId, ct);
                var current = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId, ct);

                // Qulfni kutayotganda hamshira qabul qilgan, bron bekor qilingan yoki admin o'tkazgan bo'lishi mumkin
                if (current is null || current.IsDeleted || current.StatusId != StatusIdConst.CREATED
                    || current.NurseConfirmedAt is not null || current.NurseId != oldNurseId
                    || current.NurseAssignedAt is null || current.NurseAssignedAt > cutoff)
                {
                    return false;
                }

                if (!await _availability.IsAvailableForAllAsync(candidate.Id, new[] { slot }, ct, newIsHome: isHome))
                {
                    return false;
                }

                current.NurseId = candidate.Id;
                current.NurseAssignedAt = DateTimeOffset.UtcNow;
                current.SkippedNurseIds = FormatIds(skipped);
                _uow.Bookings.Update(current);
                await _uow.SaveChangesAsync(ct);
                return true;
            }, ct);

            if (done)
            {
                await _notifications.NotifyNurseAsync(oldNurseId,
                    $"⌛ Bron #{booking.Id} ({booking.BookingDate} {booking.BookingTime}) {BookingConstants.NurseConfirmTimeoutMinutes} daqiqada qabul qilinmagani uchun boshqa hamshiraga o'tkazildi.", ct);
                await NotifyNurseAssignedAsync(booking, candidate.Id, Place(booking), ct);
                await _notifications.NotifyAdminsAsync(
                    $"⌛ Bron #{booking.Id} ({booking.BookingDate} {booking.BookingTime}): {booking.Nurse?.FullName} {BookingConstants.NurseConfirmTimeoutMinutes} daqiqada qabul qilmadi, {candidate.FullName} ga o'tkazildi.", ct);
                return true;
            }
        }

        // Boshqa bo'sh hamshira yo'q (yoki tashrif vaqti o'tib ketgan): adminga bir marta xabar, bron joyida qoladi
        var alerted = await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireRecordLockAsync(BookingAssignLockScope, bookingId, ct);
            var current = await _uow.Bookings.Query().FirstOrDefaultAsync(b => b.Id == bookingId, ct);
            if (current is null || current.NurseConfirmedAt is not null || current.AssignAlertSentAt is not null
                || current.NurseId != oldNurseId || current.StatusId != StatusIdConst.CREATED)
            {
                return false;
            }

            current.AssignAlertSentAt = DateTimeOffset.UtcNow;
            _uow.Bookings.Update(current);
            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (alerted)
        {
            await _notifications.NotifyAdminsAsync(
                $"⚠️ Bron #{booking.Id} ({booking.BookingDate} {booking.BookingTime}, {booking.FullName}, tel: {booking.Phone}): " +
                $"{booking.Nurse?.FullName} {BookingConstants.NurseConfirmTimeoutMinutes} daqiqada qabul qilmadi, boshqa bo'sh hamshira topilmadi. " +
                "Bemor bilan bog'laning yoki bronni boshqa hamshiraga o'tkazing.", ct);
        }

        return false;
    }

    private static bool TryGetSlot(Booking booking, out DateTimeOffset slot)
    {
        slot = default;
        if (!DateOnly.TryParseExact(booking.BookingDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || !TimeOnly.TryParseExact(booking.BookingTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return false;
        }

        slot = new DateTimeOffset(date.ToDateTime(time), TimeSpan.Zero);
        return true;
    }

    private static HashSet<int> ParseIds(string? text) =>
        (text ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x, out var id) ? id : 0)
            .Where(id => id > 0)
            .ToHashSet();

    private static string FormatIds(IEnumerable<int> ids) => "," + string.Join(",", ids.OrderBy(x => x)) + ",";
}

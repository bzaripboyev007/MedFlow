using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;

public class NurseAvailabilityService : INurseAvailabilityService
{
    private readonly IUnitOfWork _uow;

    public NurseAvailabilityService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    /// <summary>Band vaqt: boshlanishi va uyga tashrifmi (uyga bo'lsa yo'l vaqti qo'shiladi).</summary>
    private readonly record struct BusySlot(DateTimeOffset Start, bool IsHome);

    /// <summary>
    /// Bitta tashrif hamshira vaqtini qancha egallaydi: muolaja (30 daq) + uyga bo'lsa yo'l (40 daq).
    /// Masalan, 10:00 da Chilonzorda uyga tashrif bo'lsa, hamshira 11:10 gacha boshqa joyga ulgurmaydi.
    /// </summary>
    private static TimeSpan SlotLength(bool isHome) =>
        TimeSpan.FromMinutes(SchedulingConstants.DefaultSessionDurationMinutes
                             + (isHome ? SchedulingConstants.HomeVisitTravelBufferMinutes : 0));

    public async Task<bool> IsAvailableForAllAsync(
        int nurseId,
        IEnumerable<DateTimeOffset> times,
        CancellationToken ct = default,
        long? excludeCourseId = null,
        bool newIsHome = false,
        long? excludeBookingId = null)
    {
        var timeList = times as IReadOnlyCollection<DateTimeOffset> ?? times.ToList();

        // Avval ish jadvali va ta'til: ishlamaydigan vaqtga tashrif qo'yilmaydi
        if (await GetWorkTimeProblemAsync(nurseId, timeList, ct) is not null)
        {
            return false;
        }

        if (timeList.Count == 0)
        {
            return true;
        }

        // Faqat tekshirilayotgan vaqtlar atrofidagi band vaqtlar yuklanadi (+-1 kun - yo'l buferi uchun).
        // Ilgari hamshiraning barcha kelajakdagi seans va bronlari yuklanardi.
        var rangeFrom = timeList.Min().AddDays(-1);
        var rangeTo = timeList.Max().AddDays(1);
        var busy = await GetBusySlotsInternalAsync(nurseId, ct, excludeCourseId: excludeCourseId, excludeBookingId: excludeBookingId,
            rangeFrom: rangeFrom, rangeTo: rangeTo);
        var newLength = SlotLength(newIsHome);

        foreach (var time in timeList)
        {
            foreach (var slot in busy)
            {
                // Ikkalasidan biri uyga bo'lsa, yo'l vaqti ikki tomonga ham ta'sir qiladi:
                // band tashrifdan keyin yo'lga, yangi tashrifdan keyin ham yo'lga vaqt kerak.
                var overlaps = time < slot.Start + SlotLength(slot.IsHome) && slot.Start < time + newLength;
                if (overlaps)
                {
                    return false;
                }
            }
        }

        return true;
    }

    public async Task<string?> GetWorkTimeProblemAsync(int nurseId, IEnumerable<DateTimeOffset> times, CancellationToken ct = default)
    {
        var timeList = times.ToList();
        if (timeList.Count == 0)
        {
            return null;
        }

        var minDate = timeList.Min(t => t.Date);
        var maxDate = timeList.Max(t => t.Date);

        var leaves = await _uow.NurseLeaves.Query()
            .Where(l => l.NurseId == nurseId && l.FromDate <= maxDate && l.ToDate >= minDate)
            .ToListAsync(ct);

        var schedule = await _uow.NurseWorkSchedules.Query()
            .Where(w => w.NurseId == nurseId)
            .ToListAsync(ct);

        foreach (var time in timeList)
        {
            var date = time.Date;
            var leave = leaves.FirstOrDefault(l => date >= l.FromDate.Date && date <= l.ToDate.Date);
            if (leave is not null)
            {
                // Ta'til sababi (masalan, kasallik) - shaxsiy ma'lumot: bu xabar anonim bron formasida ham chiqadi.
                return $"Hamshira {date:dd.MM.yyyy} kuni ishlamaydi (ta'til: {leave.FromDate:dd.MM} - {leave.ToDate:dd.MM}).";
            }

            // Jadval umuman belgilanmagan bo'lsa - cheklov yo'q (eski hamshiralar uchun moslik)
            if (schedule.Count == 0)
            {
                continue;
            }

            var day = ToIsoDay(time.DayOfWeek);
            var minute = (int)time.TimeOfDay.TotalMinutes;
            var work = schedule.FirstOrDefault(w => w.DayOfWeek == day);
            if (work is null)
            {
                return $"Hamshira {date:dd.MM.yyyy} ({DayName(day)}) kuni ishlamaydi.";
            }

            if (minute < work.StartMinutes || minute + SchedulingConstants.DefaultSessionDurationMinutes > work.EndMinutes)
            {
                return $"Hamshiraning {DayName(day)} kungi ish vaqti: {FormatMinutes(work.StartMinutes)} - {FormatMinutes(work.EndMinutes)}. " +
                       "Shu oraliqdagi vaqtni tanlang.";
            }
        }

        return null;
    }

    public async Task<NurseDayInfo> GetDayInfoAsync(int nurseId, DateOnly day, CancellationToken ct = default)
    {
        var date = day.ToDateTime(TimeOnly.MinValue);
        var leave = await _uow.NurseLeaves.Query()
            .Where(l => l.NurseId == nurseId && l.FromDate <= date && l.ToDate >= date)
            .Select(l => new { l.Reason })
            .FirstOrDefaultAsync(ct);

        var schedule = await _uow.NurseWorkSchedules.Query()
            .Where(w => w.NurseId == nurseId)
            .ToListAsync(ct);

        var work = schedule.FirstOrDefault(w => w.DayOfWeek == ToIsoDay(day.DayOfWeek));

        return new NurseDayInfo
        {
            OnLeave = leave is not null,
            LeaveReason = leave?.Reason,
            HasSchedule = schedule.Count > 0,
            IsWorkingDay = leave is null && (schedule.Count == 0 || work is not null),
            Start = work is null ? null : FormatMinutes(work.StartMinutes),
            End = work is null ? null : FormatMinutes(work.EndMinutes)
        };
    }

    /// <summary>.NET: Yakshanba = 0; ISO: Dushanba = 1 ... Yakshanba = 7.</summary>
    public static int ToIsoDay(DayOfWeek day) => ((int)day + 6) % 7 + 1;

    public static string FormatMinutes(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";

    private static string DayName(int isoDay) => isoDay switch
    {
        1 => "dushanba",
        2 => "seshanba",
        3 => "chorshanba",
        4 => "payshanba",
        5 => "juma",
        6 => "shanba",
        _ => "yakshanba"
    };

    public async Task<List<(DateTimeOffset From, DateTimeOffset To)>> GetBusySlotsAsync(int nurseId, DateTime date, CancellationToken ct = default)
    {
        // Query'dan "...Z" bilan kelgan sana Kind=Local bo'lib qoladi va nol offset bilan
        // DateTimeOffset yaratishda ArgumentException (500) beradi - Kind'ni olib tashlaymiz.
        var dayStart = new DateTimeOffset(DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified), TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);

        var busy = await GetBusySlotsInternalAsync(nurseId, ct, dayStart, dayEnd);

        return busy
            .OrderBy(s => s.Start)
            .Select(s => (From: s.Start, To: s.Start + SlotLength(s.IsHome)))
            .ToList();
    }

    /// <summary>
    /// Hamshira vaqtini band qiladigan tashriflar: faol seanslar va faol bronlar.
    /// Ilgari faqat seanslar hisobga olinardi (X-8); bronlar "Yakunlandi"/"Bekor qilindi"
    /// bo'lmasa hamshira vaqtini band qiladi. Har biri uchun uyga tashrifmi - ham olinadi.
    /// </summary>
    private async Task<List<BusySlot>> GetBusySlotsInternalAsync(
        int nurseId,
        CancellationToken ct,
        DateTimeOffset? dayStart = null,
        DateTimeOffset? dayEnd = null,
        long? excludeCourseId = null,
        long? excludeBookingId = null,
        DateTimeOffset? rangeFrom = null,
        DateTimeOffset? rangeTo = null)
    {
        var sessionsQuery = _uow.Sessions.Query()
            .Where(s => s.NurseId == nurseId
                        && (s.Status == SessionStatus.Pending || s.Status == SessionStatus.Arrived || s.Status == SessionStatus.InProgress));

        if (excludeCourseId is { } excluded)
        {
            sessionsQuery = sessionsQuery.Where(s => s.CourseId != excluded);
        }

        var bookingsQuery = _uow.Bookings.Query()
            .Where(b => b.NurseId == nurseId && !b.IsDeleted && StatusIdConst.ActiveBookingStatuses.Contains(b.StatusId));

        if (excludeBookingId is { } excludedBooking)
        {
            bookingsQuery = bookingsQuery.Where(b => b.Id != excludedBooking);
        }

        if (rangeFrom is { } rf && rangeTo is { } rt)
        {
            sessionsQuery = sessionsQuery.Where(s => s.ScheduledAt >= rf && s.ScheduledAt <= rt);
            // "yyyy-MM-dd" satrlar leksikografik tartibda sanaga mos keladi
            var fromDay = rf.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var toDay = rt.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            bookingsQuery = bookingsQuery.Where(b => string.Compare(b.BookingDate, fromDay) >= 0 && string.Compare(b.BookingDate, toDay) <= 0);
        }

        if (dayStart is { } from && dayEnd is { } to)
        {
            // Oldingi kun kechqurungi uyga tashrifning yo'l vaqti ham shu kunga o'tishi mumkin,
            // lekin 70 daqiqalik bufer uchun kunni kengaytirish shart emas - soddalik uchun shu kun.
            sessionsQuery = sessionsQuery.Where(s => s.ScheduledAt >= from && s.ScheduledAt < to);

            // Bron sana/vaqti satr ko'rinishida ("yyyy-MM-dd") saqlanadi — oralig'i:
            // [from.Date, to.Date) kuniga mos keladi.
            var day = from.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            bookingsQuery = bookingsQuery.Where(b => b.BookingDate == day);
        }

        var busy = await sessionsQuery
            .Select(s => new BusySlot(s.ScheduledAt, s.Course.LocationType == LocationType.Home))
            .ToListAsync(ct);

        var activeBookings = await bookingsQuery
            .Select(b => new { b.BookingDate, b.BookingTime, b.ServiceType })
            .ToListAsync(ct);

        foreach (var booking in activeBookings)
        {
            // Bron sana/vaqti matn ko'rinishida saqlanadi: "yyyy-MM-dd" va "HH:mm".
            // Buzilgan (eski) yozuvlar seans rejalashtirishni bloklamasligi uchun o'tkazib yuboriladi.
            if (DateOnly.TryParseExact(booking.BookingDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                && TimeOnly.TryParseExact(booking.BookingTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                busy.Add(new BusySlot(
                    new DateTimeOffset(date.ToDateTime(time), TimeSpan.Zero),
                    booking.ServiceType == BookingConstants.ServiceTypeHome));
            }
        }

        return busy;
    }
}

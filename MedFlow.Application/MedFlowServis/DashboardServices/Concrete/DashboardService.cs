using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.DashboardServices.Concrete;

public class DashboardService : StatusGenericHandler, IDashboardService
{
    private const string DateFormat = "yyyy-MM-dd";

    private readonly IUnitOfWork _uow;

    public DashboardService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public async Task<List<WeeklyStatDto>?> GetWeeklyStatsAsync(string? date, CancellationToken ct = default)
    {
        if (!TryResolveDay(date, out var day))
        {
            return null;
        }

        // Hafta dushanbadan boshlanadi: DayOfWeek'da yakshanba = 0, shuning uchun (n + 6) % 7.
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        var days = Enumerable.Range(0, 7)
            .Select(i => monday.AddDays(i).ToString(DateFormat, CultureInfo.InvariantCulture))
            .ToList();

        var counts = await _uow.Bookings.Query()
            .Where(b => days.Contains(b.BookingDate)
                        && b.StatusId != StatusIdConst.CANCELED)
            .GroupBy(b => b.BookingDate)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Date, x => x.Count, ct);

        // Bron bo'lmagan kun ham 0 bilan qaytadi - grafikda yetti ustun doim to'liq turadi.
        return days
            .Select(d => new WeeklyStatDto { Date = d, Count = counts.GetValueOrDefault(d) })
            .ToList();
    }

    private bool TryResolveDay(string? date, out DateOnly day)
    {
        if (string.IsNullOrWhiteSpace(date))
        {
            day = ClinicClock.Today;
            return true;
        }

        if (DateOnly.TryParseExact(date.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return true;
        }

        AddError("Sana 'yyyy-MM-dd' formatida bo'lishi kerak.");
        return false;
    }

    public async Task<DashboardSummaryDto?> GetSummaryAsync(string? date, CancellationToken ct = default)
    {
        if (!TryResolveDay(date, out var day))
        {
            return null;
        }

        // BOOKING_DATE matn ko'rinishida ("yyyy-MM-dd") saqlanadi.
        var dayText = day.ToString(DateFormat, CultureInfo.InvariantCulture);
        // Admin o'chirgan bronlar ham hisobot uchun sanoqqa kiradi (faqat bemordan yashirilgan)
        var dayBookings = _uow.Bookings.Query()
            .Where(b => b.BookingDate == dayText);

        // Seans vaqti "devor soati" (+00:00 offset bilan mahalliy vaqt) - kun chegarasi ham shunday.
        var dayStart = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var dayEnd = dayStart.AddDays(1);
        var daySessions = _uow.Sessions.Query()
            .Where(s => s.ScheduledAt >= dayStart && s.ScheduledAt < dayEnd && s.Status != SessionStatus.Cancelled);

        // PaidAt esa haqiqiy UTC'da saqlanadi - mahalliy kun chegarasini UTC'ga suramiz.
        var paidFrom = dayStart - ClinicClock.UtcOffset;
        var paidTo = dayEnd - ClinicClock.UtcOffset;

        // Qarz: yakunlangan bron jami (xizmat + dorilar) - to'langan. Uchta oddiy so'rov + xotirada hisob
        // (ichma-ich agregatlar SQL'ga ishonchsiz o'giriladi).
        var finished = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.StatusId == StatusIdConst.FINISHED)
            .Select(b => new { b.Id, b.TotalPrice })
            .ToListAsync(ct);
        var finishedIds = finished.Select(b => b.Id).ToList();
        var medicineSums = await _uow.BookingMedicines.Query()
            .Where(m => finishedIds.Contains(m.BookingId))
            .GroupBy(m => m.BookingId)
            .Select(g => new { BookingId = g.Key, Sum = g.Sum(m => m.TotalPrice) })
            .ToDictionaryAsync(x => x.BookingId, x => x.Sum, ct);
        var bookingPayments = _uow.BookingPayments.Query();
        var paidSums = await bookingPayments
            .Where(p => finishedIds.Contains(p.BookingId))
            .GroupBy(p => p.BookingId)
            .Select(g => new { BookingId = g.Key, Sum = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.BookingId, x => x.Sum, ct);
        var debts = finished
            .Select(b => b.TotalPrice + medicineSums.GetValueOrDefault(b.Id) - paidSums.GetValueOrDefault(b.Id))
            .Where(debt => debt > 0)
            .ToList();

        return new DashboardSummaryDto
        {
            TodayBookingPaymentsTotal = await bookingPayments
                .Where(p => p.ReceivedAt >= paidFrom && p.ReceivedAt < paidTo)
                .SumAsync(p => p.Amount, ct),
            DebtorsCount = debts.Count,
            TotalDebt = debts.Sum(),
            TodaySessionsCount = await daySessions.CountAsync(ct),
            TodaySessionsDoneCount = await daySessions.CountAsync(s => s.Status == SessionStatus.Done, ct),
            TodayMissedCount = await daySessions.CountAsync(s => s.Status == SessionStatus.Missed, ct),
            ActiveCoursesCount = await _uow.Courses.Query().CountAsync(c => c.Status == CourseStatus.Active, ct),
            TodayPaymentsTotal = await _uow.Payments.Query()
                .Where(p => p.PaidAt >= paidFrom && p.PaidAt < paidTo)
                .SumAsync(p => p.TotalAmount, ct),
            TodayBookingsCount = await dayBookings.CountAsync(ct),
            PatientsCount = await _uow.Patients.Query().CountAsync(ct),
            ActiveNursesCount = await _uow.Nurses.Query().CountAsync(n => n.IsActive, ct),
            TotalNursesCount = await _uow.Nurses.Query().CountAsync(ct),
            // MedicineDto.IsLowStock bilan bir xil qoida.
            LowStockCount = await _uow.Medicines.Query().CountAsync(m => m.StockQty <= m.MinStockLevel, ct),
            // Bookings/Revenue bilan bir xil: bekor qilingan bron tushum emas.
            // Xizmat + yo'l haqi + qabul paytida berilgan dorilar. Ikki alohida oddiy SUM -
            // agregat ichida agregat (SUM(... + SUM(...))) SQL'ga xavfsiz o'girilmaydi.
            TodayRevenue = await dayBookings
                               .Where(b => b.StatusId != StatusIdConst.CANCELED)
                               .SumAsync(b => b.TotalPrice, ct)
                           + await _uow.BookingMedicines.Query()
                               .Where(m => m.Booking.BookingDate == dayText && m.Booking.StatusId != StatusIdConst.CANCELED)
                               .SumAsync(m => m.TotalPrice, ct)
        };
    }
}

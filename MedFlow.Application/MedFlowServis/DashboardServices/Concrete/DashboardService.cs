using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.PatientServices;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.DashboardServices.Concrete;

public partial class DashboardService : StatusGenericHandler, IDashboardService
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

        // Qarz: yakunlangan bron jami (xizmat + dorilar) - to'langan. Har bron uchun bog'liq quyi so'rovlar
        // bilan bazaning o'zida hisoblanadi: ilgari barcha yakunlangan bronlar xotiraga yuklanardi.
        var bookingPayments = _uow.BookingPayments.Query();
        var bookingMedicines = _uow.BookingMedicines.Query();
        var debtQuery = _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.StatusId == StatusIdConst.FINISHED)
            .Select(b => b.TotalPrice
                         + (bookingMedicines.Where(m => m.BookingId == b.Id).Sum(m => (decimal?)m.TotalPrice) ?? 0m)
                         - (bookingPayments.Where(p => p.BookingId == b.Id).Sum(p => (decimal?)p.Amount) ?? 0m))
            .Where(debt => debt > 0);
        var debtorsCount = await debtQuery.CountAsync(ct);
        var totalDebt = debtorsCount == 0 ? 0m : await debtQuery.SumAsync(ct);
        var visited = StatusIdConst.VisitedBookingStatuses;
        var batches = _uow.MedicineBatches.Query();
        var stockToday = ClinicClock.Today.ToDateTime(TimeOnly.MinValue);

        return new DashboardSummaryDto
        {
            TodayBookingPaymentsTotal = await bookingPayments
                .Where(p => p.ReceivedAt >= paidFrom && p.ReceivedAt < paidTo)
                .SumAsync(p => p.Amount, ct),
            DebtorsCount = debtorsCount,
            TotalDebt = totalDebt,
            TodaySessionsCount = await daySessions.CountAsync(ct),
            TodaySessionsDoneCount = await daySessions.CountAsync(s => s.Status == SessionStatus.Done, ct),
            TodayMissedCount = await daySessions.CountAsync(s => s.Status == SessionStatus.Missed, ct),
            ActiveCoursesCount = await _uow.Courses.Query().CountAsync(c => c.Status == CourseStatus.Active, ct),
            TodayPaymentsTotal = await _uow.Payments.Query()
                .Where(p => p.PaidAt >= paidFrom && p.PaidAt < paidTo)
                .SumAsync(p => p.TotalAmount, ct),
            TodayBookingsCount = await dayBookings.CountAsync(ct),
            // Bazadagi hamma bemor yozuvi (bemorlar oynasidagi ro'yxat bilan bir xil)
            PatientsCount = await PatientRecords.Bookings(_uow).CountAsync(ct)
                            + await PatientRecords.CardsWithoutBooking(_uow).CountAsync(ct),
            ActiveNursesCount = await _uow.Nurses.Query().CountAsync(n => n.IsActive, ct),
            TotalNursesCount = await _uow.Nurses.Query().CountAsync(ct),
            // Kam qoldiq - berish mumkin bo'lgan (muddati o'tmagan) qoldiq bo'yicha: muddati o'tgan dori
            // javonda tursa ham bemorga berilmaydi, shuning uchun "bor" deb hisoblanmasligi kerak.
            LowStockCount = await _uow.Medicines.Query().CountAsync(m =>
                (batches.Where(b => b.MedicineId == m.Id && b.RemainingQty > 0 && b.ExpiryDate >= stockToday)
                     .Sum(b => (int?)b.RemainingQty) ?? 0) <= m.MinStockLevel, ct),
            // Bookings/Revenue bilan aynan bir xil qoida: faqat bemor haqiqatda kelgan bronlar
            // (Kelgan / Jarayonda / Yakunlandi). Ilgari 'Yangi' (hali kelmagan) bronlar ham qo'shilardi.
            // Xizmat + yo'l haqi + qabul paytida berilgan dorilar. Ikki alohida oddiy SUM -
            // agregat ichida agregat (SUM(... + SUM(...))) SQL'ga xavfsiz o'girilmaydi.
            TodayRevenue = await dayBookings
                               .Where(b => visited.Contains(b.StatusId))
                               .SumAsync(b => b.TotalPrice, ct)
                           + await _uow.BookingMedicines.Query()
                               .Where(m => m.Booking.BookingDate == dayText && visited.Contains(m.Booking.StatusId))
                               .SumAsync(m => m.TotalPrice, ct)
        };
    }
}

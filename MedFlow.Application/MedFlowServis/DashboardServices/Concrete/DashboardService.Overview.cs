using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.PatientServices;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.MedFlowServis.DashboardServices.Concrete;

/// <summary>Yangi bosh sahifa: kartalar, chiziqlar, jadval, bildirishnomalar va hafta/oy/yil grafigi.</summary>
public partial class DashboardService
{
    private const int TrendDays = 14;
    private const int NotificationsPerType = 5;
    private const int RecentOrdersTake = 5;

    private static string Text(DateOnly day) => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static List<string> DayRange(DateOnly from, DateOnly to)
        => Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(i => Text(from.AddDays(i))).ToList();

    public async Task<VisitStatsDto?> GetVisitStatsAsync(string? period, string? date, CancellationToken ct = default)
    {
        if (!TryResolveDay(date, out var day))
        {
            return null;
        }

        var kind = string.IsNullOrWhiteSpace(period) ? "week" : period.Trim().ToLowerInvariant();
        DateOnly from, to;
        switch (kind)
        {
            case "week":
                from = MondayOf(day);
                to = from.AddDays(6);
                break;
            case "month":
                from = new DateOnly(day.Year, day.Month, 1);
                to = from.AddMonths(1).AddDays(-1);
                break;
            case "year":
                from = new DateOnly(day.Year, 1, 1);
                to = new DateOnly(day.Year, 12, 31);
                break;
            default:
                AddError("Davr 'week', 'month' yoki 'year' bo'lishi kerak.");
                return null;
        }

        var days = DayRange(from, to);
        var counts = await _uow.Bookings.Query()
            .Where(b => days.Contains(b.BookingDate) && b.StatusId != StatusIdConst.CANCELED)
            .GroupBy(b => b.BookingDate)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Date, x => x.Count, ct);
        var revenue = await RevenueByDayAsync(days, ct);

        // Bo'sh kun (yil grafigida - bo'sh oy) ham 0 bilan qaytadi
        var points = days
            .GroupBy(d => kind == "year" ? d[..7] + "-01" : d)
            .Select(g => new VisitPointDto
            {
                Date = g.Key,
                Count = g.Sum(d => counts.GetValueOrDefault(d)),
                Revenue = g.Sum(d => revenue.GetValueOrDefault(d))
            })
            .ToList();

        return new VisitStatsDto
        {
            Period = kind,
            From = days[0],
            To = days[^1],
            TotalCount = points.Sum(p => p.Count),
            TotalRevenue = points.Sum(p => p.Revenue),
            Points = points
        };
    }

    public async Task<DashboardOverviewDto> GetOverviewAsync(CancellationToken ct = default)
    {
        var today = ClinicClock.Today;
        var todayText = Text(today);
        var summary = (await GetSummaryAsync(null, ct))!;

        // "Bugun yoki keyin": sana matn ko'rinishida, lekin doim "yyyy-MM-dd" - tartibi sana tartibi bilan bir xil
        var upcoming = _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && string.Compare(b.BookingDate, todayText) >= 0);

        var schedule = await TodayScheduleAsync(today, ct);
        return new DashboardOverviewDto
        {
            Summary = summary,
            Trends = await TrendsAsync(today, summary.PatientsCount, ct),
            PendingCount = await upcoming.CountAsync(b => b.StatusId == StatusIdConst.CREATED, ct),
            HomeCallsCount = await upcoming.CountAsync(b => b.ServiceType == BookingConstants.ServiceTypeHome
                                                            && StatusIdConst.ActiveBookingStatuses.Contains(b.StatusId), ct),
            TodayOpenCount = schedule.Count(s => s.IsOpen),
            PatientFlow = await PatientFlowAsync(today, ct),
            TodaySchedule = schedule,
            RecentOrders = await RecentOrdersAsync(ct),
            Notifications = await NotificationsAsync(today, schedule, ct)
        };
    }

    /// <summary>Bookings/Revenue va kartadagi tushum bilan bir xil qoida: faqat bemor haqiqatda kelgan bronlar.</summary>
    private async Task<Dictionary<string, decimal>> RevenueByDayAsync(List<string> days, CancellationToken ct)
    {
        var visited = StatusIdConst.VisitedBookingStatuses;
        var result = await _uow.Bookings.Query()
            .Where(b => days.Contains(b.BookingDate) && visited.Contains(b.StatusId))
            .GroupBy(b => b.BookingDate)
            .Select(g => new { Date = g.Key, Sum = g.Sum(b => b.TotalPrice) })
            .ToDictionaryAsync(x => x.Date, x => x.Sum, ct);
        var medicines = await _uow.BookingMedicines.Query()
            .Where(m => days.Contains(m.Booking.BookingDate) && visited.Contains(m.Booking.StatusId))
            .GroupBy(m => m.Booking.BookingDate)
            .Select(g => new { Date = g.Key, Sum = g.Sum(m => m.TotalPrice) })
            .ToListAsync(ct);
        foreach (var m in medicines)
        {
            result[m.Date] = result.GetValueOrDefault(m.Date) + m.Sum;
        }

        return result;
    }

    private async Task<DashboardTrendsDto> TrendsAsync(DateOnly today, int patientsNow, CancellationToken ct)
    {
        var from = today.AddDays(-(TrendDays - 1));
        var days = DayRange(from, today);

        // Kartadagi "bugungi bronlar" bilan bir xil qoida: shu kungi hamma bron
        var bookings = await _uow.Bookings.Query()
            .Where(b => days.Contains(b.BookingDate))
            .GroupBy(b => b.BookingDate)
            .Select(g => new { Date = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Date, x => x.Count, ct);

        var working = (await _uow.Bookings.Query()
                .Where(b => days.Contains(b.BookingDate) && !b.IsDeleted && b.StatusId != StatusIdConst.CANCELED)
                .Select(b => new { b.BookingDate, b.NurseId })
                .Distinct()
                .ToListAsync(ct))
            .Select(x => (Day: x.BookingDate, x.NurseId));
        var wallFrom = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var wallTo = wallFrom.AddDays(TrendDays);
        var sessionNurses = (await _uow.Sessions.Query()
                .Where(s => s.ScheduledAt >= wallFrom && s.ScheduledAt < wallTo
                            && s.Status != SessionStatus.Cancelled && s.Status != SessionStatus.Rescheduled)
                .Select(s => new { s.ScheduledAt, s.NurseId })
                .ToListAsync(ct))
            .Select(x => (Day: Text(DateOnly.FromDateTime(x.ScheduledAt.DateTime)), x.NurseId));
        var nurses = working.Concat(sessionNurses).Distinct()
            .GroupBy(x => x.Day).ToDictionary(g => g.Key, g => g.Count());

        // CreatedAt haqiqiy UTC'da - klinika kuniga o'tkazib sanaymiz
        var utcFrom = wallFrom - ClinicClock.UtcOffset;
        string LocalDay(DateTimeOffset t) => Text(DateOnly.FromDateTime(t.UtcDateTime + ClinicClock.UtcOffset));
        var created = (await PatientRecords.Bookings(_uow)
                .Where(b => b.CreatedAt >= utcFrom).Select(b => b.CreatedAt).ToListAsync(ct))
            .GroupBy(LocalDay).ToDictionary(g => g.Key, g => g.Count());
        var cards = (await PatientRecords.CardsWithoutBooking(_uow)
                .Where(p => p.CreatedAt >= utcFrom).Select(p => p.CreatedAt).ToListAsync(ct))
            .GroupBy(LocalDay).ToDictionary(g => g.Key, g => g.Count());

        // Hozirgi jami sondan orqaga yuramiz: kun oxiridagi jami = keyingi kunniki - keyingi kuni qo'shilganlar
        var patients = new int[TrendDays];
        var total = patientsNow;
        for (var i = TrendDays - 1; i >= 0; i--)
        {
            patients[i] = total;
            total -= created.GetValueOrDefault(days[i]) + cards.GetValueOrDefault(days[i]);
        }

        var revenue = await RevenueByDayAsync(days, ct);
        return new DashboardTrendsDto
        {
            Days = days,
            Bookings = days.Select(d => bookings.GetValueOrDefault(d)).ToList(),
            Patients = patients.ToList(),
            WorkingNurses = days.Select(d => nurses.GetValueOrDefault(d)).ToList(),
            NewOrders = days.Select(d => created.GetValueOrDefault(d)).ToList(),
            Revenue = days.Select(d => revenue.GetValueOrDefault(d)).ToList()
        };
    }

    private async Task<PatientFlowDto> PatientFlowAsync(DateOnly today, CancellationToken ct)
    {
        var monday = MondayOf(today);
        var thisWeek = DayRange(monday, today);
        var lastWeek = DayRange(monday.AddDays(-7), today.AddDays(-7));

        var byType = await _uow.Bookings.Query()
            .Where(b => thisWeek.Contains(b.BookingDate) && b.StatusId != StatusIdConst.CANCELED)
            .GroupBy(b => b.PatientType)
            .Select(g => new { Type = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var total = byType.Sum(x => x.Count);
        var children = byType.Where(x => x.Type == BookingConstants.PatientTypeChild).Sum(x => x.Count);

        return new PatientFlowDto
        {
            Total = total,
            Children = children,
            Adults = total - children,
            PreviousTotal = await _uow.Bookings.Query()
                .CountAsync(b => lastWeek.Contains(b.BookingDate) && b.StatusId != StatusIdConst.CANCELED, ct)
        };
    }

    /// <summary>Bugungi bronlar va kurs seanslari, vaqt bo'yicha (jurnaldan o'chirilgan bronlarsiz).</summary>
    private async Task<List<ScheduleItemDto>> TodayScheduleAsync(DateOnly today, CancellationToken ct)
    {
        var todayText = Text(today);
        var from = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var to = from.AddDays(1);

        var bookings = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.BookingDate == todayText)
            .Select(b => new ScheduleItemDto
            {
                Kind = "booking",
                Id = b.Id,
                Time = b.BookingTime,
                PatientName = b.FullName,
                Service = b.ServiceType,
                NurseName = b.Nurse.FullName,
                Status = b.StatusId == StatusIdConst.CREATED && b.NurseConfirmedAt != null
                    ? StatusIdConst.NurseConfirmedName
                    : b.Status.NameUz,
                IsOpen = StatusIdConst.ActiveBookingStatuses.Contains(b.StatusId)
            })
            .ToListAsync(ct);

        var sessions = await _uow.Sessions.Query()
            .Where(s => s.ScheduledAt >= from && s.ScheduledAt < to
                        && s.Status != SessionStatus.Cancelled && s.Status != SessionStatus.Rescheduled)
            .Select(s => new
            {
                s.Id, s.ScheduledAt, s.Status,
                Patient = s.Course.Patient.FullName, Service = s.Course.ServiceType.Name, Nurse = s.Nurse.FullName
            })
            .ToListAsync(ct);

        return bookings
            .Concat(sessions.Select(s => new ScheduleItemDto
            {
                Kind = "session",
                Id = s.Id,
                Time = s.ScheduledAt.ToString("HH:mm", CultureInfo.InvariantCulture),
                PatientName = s.Patient,
                Service = s.Service,
                NurseName = s.Nurse,
                // Bron holatlari bilan bir xil nomlar - jadvalda ikkalasi yonma-yon turadi
                Status = s.Status switch
                {
                    SessionStatus.Arrived or SessionStatus.InProgress => "Jarayonda",
                    SessionStatus.Done => "Yakunlandi",
                    SessionStatus.Missed => "O'tkazib yuborildi",
                    _ => "Yangi"
                },
                IsOpen = s.Status is SessionStatus.Pending or SessionStatus.Arrived or SessionStatus.InProgress
            }))
            .OrderBy(x => x.Time, StringComparer.Ordinal).ThenBy(x => x.Id)
            .ToList();
    }

    private async Task<List<RecentOrderDto>> RecentOrdersAsync(CancellationToken ct)
    {
        var medicines = _uow.BookingMedicines.Query();
        var payments = _uow.BookingPayments.Query();
        return await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted)
            .OrderByDescending(b => b.Id)
            .Take(RecentOrdersTake)
            .Select(b => new RecentOrderDto
            {
                Id = b.Id,
                FullName = b.FullName,
                ServiceType = b.ServiceType,
                Total = b.TotalPrice + (medicines.Where(m => m.BookingId == b.Id).Sum(m => (decimal?)m.TotalPrice) ?? 0m),
                PaidTotal = payments.Where(p => p.BookingId == b.Id).Sum(p => (decimal?)p.Amount) ?? 0m,
                PaymentMethod = payments.Where(p => p.BookingId == b.Id)
                    .OrderByDescending(p => p.ReceivedAt).Select(p => (PaymentMethod?)p.Method).FirstOrDefault(),
                Status = b.StatusId == StatusIdConst.CREATED && b.NurseConfirmedAt != null
                    ? StatusIdConst.NurseConfirmedName
                    : b.Status.NameUz
            })
            .ToListAsync(ct);
    }

    private async Task<List<DashboardNotificationDto>> NotificationsAsync(DateOnly today, List<ScheduleItemDto> schedule, CancellationToken ct)
    {
        var todayText = Text(today);
        var dayStartUtc = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) - ClinicClock.UtcOffset;
        static string Hm(DateTimeOffset utc) => (utc.UtcDateTime + ClinicClock.UtcOffset).ToString("HH:mm", CultureInfo.InvariantCulture);

        // Hamshira hali "Qabul qildim" bosmagan bronlar
        var unconfirmed = await _uow.Bookings.Query()
            .Where(b => !b.IsDeleted && b.StatusId == StatusIdConst.CREATED && b.NurseConfirmedAt == null
                        && b.NurseAssignedAt != null && string.Compare(b.BookingDate, todayText) >= 0)
            .OrderByDescending(b => b.NurseAssignedAt)
            .Take(NotificationsPerType)
            .Select(b => new { b.Id, Nurse = b.Nurse.FullName, At = b.NurseAssignedAt!.Value, b.NurseId })
            .ToListAsync(ct);

        // Kartadagi LowStockCount bilan bir xil qoida
        var batches = _uow.MedicineBatches.Query();
        var stockToday = today.ToDateTime(TimeOnly.MinValue);
        var lowStock = await _uow.Medicines.Query()
            .Select(m => new
            {
                m.Id, m.Name, m.Unit, m.MinStockLevel,
                Left = batches.Where(b => b.MedicineId == m.Id && b.RemainingQty > 0 && b.ExpiryDate >= stockToday)
                    .Sum(b => (int?)b.RemainingQty) ?? 0
            })
            .Where(m => m.Left <= m.MinStockLevel)
            .OrderBy(m => m.Left).ThenBy(m => m.Name)
            .Take(NotificationsPerType)
            .ToListAsync(ct);

        var newPatients = await _uow.Patients.Query()
            .Where(p => p.CreatedAt >= dayStartUtc)
            .OrderByDescending(p => p.CreatedAt)
            .Take(NotificationsPerType)
            .Select(p => new { p.Id, p.FullName, p.Phone, p.CreatedAt })
            .ToListAsync(ct);

        var now = ClinicClock.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
        var next = schedule.FirstOrDefault(s => s.IsOpen && s.Status != "Jarayonda" && string.CompareOrdinal(s.Time, now) >= 0);

        var timed = unconfirmed.Select(b => (b.At, Item: new DashboardNotificationDto
            {
                // Bron boshqa hamshiraga o'tsa - bu yangi xabar
                Key = $"unconfirmed-{b.Id}-{b.NurseId}", Type = "unconfirmed", Name = b.Nurse, RefId = b.Id, Time = Hm(b.At)
            }))
            .Concat(newPatients.Select(p => (At: p.CreatedAt, Item: new DashboardNotificationDto
            {
                Key = $"patient-{p.Id}", Type = "new-patient", Name = p.FullName, Detail = p.Phone, RefId = p.Id, Time = Hm(p.CreatedAt)
            })))
            .OrderByDescending(x => x.At)
            .Select(x => x.Item);

        var result = new List<DashboardNotificationDto>();
        if (next is not null)
        {
            result.Add(new DashboardNotificationDto
            {
                Key = $"next-{next.Kind}-{next.Id}", Type = "next-visit", Name = next.PatientName, Detail = next.NurseName,
                RefId = next.Id, Time = next.Time
            });
        }

        result.AddRange(timed);
        result.AddRange(lowStock.Select(m => new DashboardNotificationDto
        {
            Key = $"stock-{m.Id}-{todayText}", Type = "low-stock", Name = m.Name, Detail = $"{m.Left} {m.Unit}".Trim(), RefId = m.Id
        }));
        return result;
    }
}

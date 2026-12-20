using System.Globalization;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.BookingServices;
using MedFlow.Application.MedFlowServis.BookingServices.Concrete;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MedFlow.Application.MedFlowServis.ReportServices;

/// <summary>Umumiy jadval: ekranda ham, Excel'da ham bir xil ko'rinadi.</summary>
public class ReportTable
{
    public string Name { get; set; } = null!;
    public string Title { get; set; } = null!;
    public List<string> Columns { get; set; } = new();
    public List<List<object?>> Rows { get; set; } = new();
    /// <summary>Oxirgi "Jami" qatori (bo'lsa).</summary>
    public List<object?>? Totals { get; set; }
}

public interface IReportService
{
    /// <summary>Hisobot nomlari: revenue, nurses, nurse-medicines, medicine-movement, top-medicines, debtors, missed.</summary>
    Task<ReportTable?> BuildAsync(string name, DateOnly from, DateOnly to, CancellationToken ct = default);
}

public class ReportService : IReportService
{
    private readonly IUnitOfWork _uow;
    private readonly IBookingService _bookings;
    private readonly PricingOptions _pricing;

    public ReportService(IUnitOfWork uow, IBookingService bookings, IOptions<PricingOptions> pricing)
    {
        _uow = uow;
        _bookings = bookings;
        _pricing = pricing.Value;
    }

    public async Task<ReportTable?> BuildAsync(string name, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        // "Devor soati" (seanslar) va haqiqiy UTC (to'lovlar, dori harakati) uchun chegaralar.
        var wallFrom = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var wallTo = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var utcFrom = wallFrom - ClinicClock.UtcOffset;
        var utcTo = wallTo - ClinicClock.UtcOffset;

        return name.ToLowerInvariant() switch
        {
            "revenue" => await RevenueAsync(utcFrom, utcTo, ct),
            "nurses" => await NursesAsync(wallFrom, wallTo, ct),
            "nurse-medicines" => await NurseMedicinesAsync(utcFrom, utcTo, ct),
            "medicine-movement" => await MovementAsync(utcFrom, utcTo, ct),
            "top-medicines" => await TopMedicinesAsync(utcFrom, utcTo, ct),
            "debtors" => await DebtorsAsync(ct),
            "missed" => await MissedAsync(wallFrom, wallTo, ct),
            _ => null
        };
    }

    private static string Day(DateTimeOffset utc) => utc.Add(ClinicClock.UtcOffset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<ReportTable> RevenueAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var courses = await _uow.Payments.Query()
            .Where(p => p.PaidAt >= from && p.PaidAt < to)
            .Select(p => new { p.PaidAt, p.ServiceAmount, p.MedicineAmount, p.TransportAmount })
            .ToListAsync(ct);
        var bookings = await _uow.BookingPayments.Query()
            .Where(p => p.ReceivedAt >= from && p.ReceivedAt < to)
            .Select(p => new { p.ReceivedAt, p.Amount })
            .ToListAsync(ct);

        var days = new SortedDictionary<string, decimal[]>();
        decimal[] Row(string d) => days.TryGetValue(d, out var r) ? r : days[d] = new decimal[4];
        foreach (var p in courses)
        {
            var r = Row(Day(p.PaidAt));
            r[0] += p.ServiceAmount; r[1] += p.MedicineAmount; r[2] += p.TransportAmount;
        }
        foreach (var b in bookings) Row(Day(b.ReceivedAt))[3] += b.Amount;

        var t = new ReportTable
        {
            Name = "revenue",
            Title = "Oylik tushum (kunlar kesimida)",
            Columns = { "Sana", "Kurs: xizmat", "Kurs: dori", "Kurs: transport", "Bron to'lovlari", "Jami" }
        };
        var sum = new decimal[4];
        foreach (var (d, r) in days)
        {
            t.Rows.Add(new List<object?> { d, r[0], r[1], r[2], r[3], r.Sum() });
            for (var i = 0; i < 4; i++) sum[i] += r[i];
        }
        t.Totals = new List<object?> { "Jami", sum[0], sum[1], sum[2], sum[3], sum.Sum() };
        return t;
    }

    private async Task<ReportTable> NursesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var sessions = await _uow.Sessions.Query()
            .Where(s => s.ScheduledAt >= from && s.ScheduledAt < to)
            .Select(s => new { s.NurseId, s.Status, s.ScheduledAt, s.ActualStartAt })
            .ToListAsync(ct);
        var nurses = await _uow.Nurses.Query().Select(n => new { n.Id, n.FullName, n.Rating }).ToListAsync(ct);

        var t = new ReportTable
        {
            Name = "nurses",
            Title = "Hamshira samaradorligi",
            Columns = { "Hamshira", "O'tkazgan seans", "O'tkazib yuborilgan", "O'rtacha kechikish (daqiqa)", "Reyting" }
        };
        foreach (var n in nurses)
        {
            var mine = sessions.Where(s => s.NurseId == n.Id).ToList();
            if (mine.Count == 0) continue;
            var delays = mine.Where(s => s.Status == SessionStatus.Done && s.ActualStartAt != null)
                .Select(s => (s.ActualStartAt!.Value - s.ScheduledAt).TotalMinutes).ToList();
            t.Rows.Add(new List<object?>
            {
                n.FullName,
                mine.Count(s => s.Status == SessionStatus.Done),
                mine.Count(s => s.Status == SessionStatus.Missed),
                delays.Count > 0 ? Math.Round(delays.Average(), 1) : null,
                n.Rating
            });
        }
        t.Rows = t.Rows.OrderByDescending(r => (int)r[1]!).ToList();
        return t;
    }

    private async Task<ReportTable> MovementAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var medicines = await _uow.Medicines.Query().Select(m => new { m.Id, m.Name, m.Unit }).ToListAsync(ct);
        var batches = await _uow.MedicineBatches.Query()
            .Select(b => new { b.MedicineId, b.ReceivedQty, b.RemainingQty, b.ReceivedAt, b.WrittenOffQty, b.WrittenOffAt })
            .ToListAsync(ct);
        // Ombor (partiya)dan chiqqanlar: shkafdan berilgani (BatchId yo'q) omborga tegmaydi.
        var issues = await _uow.MedicineIssues.Query().Where(i => i.BatchId != null && i.IssuedAt >= from)
            .Select(i => new { i.MedicineId, i.Quantity, i.IssuedAt }).ToListAsync(ct);
        var bookingIssues = await _uow.BookingMedicines.Query().Where(i => i.BatchId != null && i.IssuedAt >= from)
            .Select(i => new { i.MedicineId, i.Quantity, i.IssuedAt }).ToListAsync(ct);
        var outs = issues.Concat(bookingIssues).ToList();

        var t = new ReportTable
        {
            Name = "medicine-movement",
            Title = "Dori harakati (qoldiq + kirim − chiqim)",
            Columns = { "Dori", "Birlik", "Davr boshida", "Kirim", "Chiqim (berilgan)", "Hisobdan chiqarilgan", "Davr oxirida" }
        };

        foreach (var m in medicines)
        {
            var mb = batches.Where(b => b.MedicineId == m.Id).ToList();
            var mo = outs.Where(o => o.MedicineId == m.Id).ToList();

            var inPeriod = mb.Where(b => b.ReceivedAt >= from && b.ReceivedAt < to).Sum(b => b.ReceivedQty);
            var outPeriod = mo.Where(o => o.IssuedAt < to).Sum(o => o.Quantity);
            var woPeriod = mb.Where(b => b.WrittenOffAt >= from && b.WrittenOffAt < to).Sum(b => b.WrittenOffQty);

            // Hozirgi qoldiqdan davr oxirigacha bo'lgan keyingi harakatlarni teskari qaytaramiz.
            var current = mb.Sum(b => b.RemainingQty);
            var inAfter = mb.Where(b => b.ReceivedAt >= to).Sum(b => b.ReceivedQty);
            var outAfter = mo.Where(o => o.IssuedAt >= to).Sum(o => o.Quantity);
            var woAfter = mb.Where(b => b.WrittenOffAt >= to).Sum(b => b.WrittenOffQty);
            var closing = current - inAfter + outAfter + woAfter;
            var opening = closing - inPeriod + outPeriod + woPeriod;

            if (opening == 0 && inPeriod == 0 && outPeriod == 0 && woPeriod == 0 && closing == 0) continue;
            t.Rows.Add(new List<object?> { m.Name, m.Unit, opening, inPeriod, outPeriod, woPeriod, closing });
        }
        return t;
    }

    /// <summary>
    /// Qaysi hamshira qaysi bemorga qaysi dorini qachon va qancha ishlatgan (bron + kurs seanslari).
    /// Hamshira bo'yicha guruhlangan, har hamshira oxirida o'z jami qatori bilan.
    /// </summary>
    private async Task<ReportTable> NurseMedicinesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var bookingRows = await _uow.BookingMedicines.Query()
            .Where(i => i.IssuedAt >= from && i.IssuedAt < to)
            .Select(i => new
            {
                Nurse = i.Nurse.FullName,
                i.IssuedAt,
                Patient = i.Booking.FullName,
                Medicine = i.Medicine.Name,
                i.Medicine.Unit,
                i.Quantity,
                Sum = i.TotalPrice,
                Source = "Bron #" + i.BookingId
            })
            .ToListAsync(ct);

        var courseRows = await _uow.MedicineIssues.Query()
            .Where(i => i.IssuedAt >= from && i.IssuedAt < to)
            .Select(i => new
            {
                Nurse = i.Nurse.FullName,
                i.IssuedAt,
                Patient = i.Patient.FullName,
                Medicine = i.Medicine.Name,
                i.Medicine.Unit,
                i.Quantity,
                Sum = i.Quantity * i.PriceAtIssue,
                Source = "Kurs seansi #" + i.SessionId
            })
            .ToListAsync(ct);

        var t = new ReportTable
        {
            Name = "nurse-medicines",
            Title = "Hamshiralar bo'yicha dori sarfi",
            Columns = { "Hamshira", "Vaqt", "Bemor", "Dori", "Soni", "Birlik", "Summa (so'm)", "Qayerda" }
        };

        var totalQty = 0;
        var totalSum = 0m;
        foreach (var g in bookingRows.Concat(courseRows).GroupBy(r => r.Nurse ?? "—").OrderBy(g => g.Key))
        {
            foreach (var r in g.OrderBy(r => r.IssuedAt))
            {
                var local = r.IssuedAt.Add(ClinicClock.UtcOffset).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                t.Rows.Add(new List<object?> { g.Key, local, r.Patient, r.Medicine, r.Quantity, r.Unit, r.Sum, r.Source });
            }
            var qty = g.Sum(r => r.Quantity);
            var sum = g.Sum(r => r.Sum);
            t.Rows.Add(new List<object?> { $"{g.Key}: jami", null, $"{g.Select(r => r.Patient).Distinct().Count()} bemor", null, qty, null, sum, null });
            totalQty += qty;
            totalSum += sum;
        }
        t.Totals = new List<object?> { "Jami", null, null, null, totalQty, null, totalSum, null };
        return t;
    }

    private async Task<ReportTable> TopMedicinesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var names = await _uow.Medicines.Query().ToDictionaryAsync(m => m.Id, m => m.Name, ct);
        var courseIssues = await _uow.MedicineIssues.Query().Where(i => i.IssuedAt >= from && i.IssuedAt < to)
            .Select(i => new { i.MedicineId, i.Quantity, Sum = i.Quantity * i.PriceAtIssue }).ToListAsync(ct);
        var bookingIssues = await _uow.BookingMedicines.Query().Where(i => i.IssuedAt >= from && i.IssuedAt < to)
            .Select(i => new { i.MedicineId, i.Quantity, Sum = i.TotalPrice }).ToListAsync(ct);

        var t = new ReportTable
        {
            Name = "top-medicines",
            Title = "Eng ko'p ishlatilgan dorilar",
            Columns = { "Dori", "Soni (dona)", "Summa (so'm)" }
        };
        var rows = courseIssues.Concat(bookingIssues)
            .GroupBy(x => x.MedicineId)
            .Select(g => new { Name = names.GetValueOrDefault(g.Key, $"#{g.Key}"), Qty = g.Sum(x => x.Quantity), Sum = g.Sum(x => x.Sum) })
            .OrderByDescending(x => x.Qty);
        foreach (var r in rows) t.Rows.Add(new List<object?> { r.Name, r.Qty, r.Sum });
        return t;
    }

    private async Task<ReportTable> DebtorsAsync(CancellationToken ct)
    {
        var debtors = await _bookings.GetDebtorsAsync(ct);
        var t = new ReportTable
        {
            Name = "debtors",
            Title = "Qarzdorlar (to'lanmagan bronlar va yakunlangan, lekin to'lovi yozilmagan kurslar)",
            Columns = { "Hujjat", "Bemor", "Telefon", "Sana", "Jami", "To'langan", "Qarz" }
        };
        foreach (var b in debtors.Items)
            t.Rows.Add(new List<object?> { $"Bron #{b.Id}", b.FullName, b.Phone, b.BookingDate, b.GrandTotal, b.PaidTotal, b.Debt });

        // Kurslar: to'lov kurs yakunida bir martada yoziladi. Yakunlangan (yoki bajarilgan seansi bor bekor
        // qilingan) kursning to'lovi hali yozilmagan bo'lsa - bu qarz. Summa taxminiy: to'lov yaratilganda
        // shkaf qoldiqlari ham qo'shilishi mumkin.
        var unpaidCourses = await _uow.Courses.Query()
            .Where(c => (c.Status == CourseStatus.Done || (c.Status == CourseStatus.Cancelled && c.CompletedSessions > 0))
                        && !_uow.Payments.Query().Any(p => p.CourseId == c.Id))
            .OrderBy(c => c.StartDate)
            .Select(c => new
            {
                c.Id,
                PatientName = c.Patient.FullName,
                Phone = c.Patient.Phone ?? (c.Patient.Parent != null ? c.Patient.Parent.Phone : null),
                c.StartDate,
                Service = (c.PricePerSession ?? c.ServiceType.PricePerSession) * c.CompletedSessions,
                c.LocationType,
                c.CompletedSessions,
                c.HomeVisitFee,
                Medicines = _uow.MedicineIssues.Query().Where(i => i.Session.CourseId == c.Id).Sum(i => (decimal?)i.PriceAtIssue) ?? 0m
            })
            .ToListAsync(ct);

        var courseDebt = 0m;
        foreach (var c in unpaidCourses)
        {
            var transport = c.LocationType == LocationType.Home && c.CompletedSessions > 0 ? c.HomeVisitFee ?? _pricing.HomeVisitFee : 0m;
            var total = c.Service + c.Medicines + transport;
            courseDebt += total;
            t.Rows.Add(new List<object?> { $"Kurs #{c.Id}", c.PatientName, c.Phone, c.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), total, 0m, total });
        }

        t.Totals = new List<object?> { "Jami", null, null, null, null, null, debtors.TotalDebt + courseDebt };
        return t;
    }

    private async Task<ReportTable> MissedAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var rows = await _uow.Sessions.Query()
            .Where(s => s.ScheduledAt >= from && s.ScheduledAt < to
                        && (s.Status == SessionStatus.Done || s.Status == SessionStatus.Missed))
            .Select(s => new { s.ScheduledAt, s.Status })
            .ToListAsync(ct);

        var t = new ReportTable
        {
            Name = "missed",
            Title = "O'tkazib yuborilgan seanslar (hafta kuni va soat bo'yicha)",
            Columns = { "Hafta kuni", "Soat", "Jami seans", "O'tkazib yuborilgan", "Ulushi (%)" }
        };
        string[] dayNames = { "Yakshanba", "Dushanba", "Seshanba", "Chorshanba", "Payshanba", "Juma", "Shanba" };
        var groups = rows
            .GroupBy(r => new { Dow = ((int)r.ScheduledAt.DayOfWeek + 6) % 7, r.ScheduledAt.Hour })
            .Select(g => new
            {
                g.Key.Dow, g.Key.Hour, Total = g.Count(), Missed = g.Count(x => x.Status == SessionStatus.Missed),
                Day = dayNames[((g.Key.Dow + 1) % 7)]
            })
            .Where(g => g.Missed > 0)
            .OrderByDescending(g => g.Missed).ThenBy(g => g.Dow).ThenBy(g => g.Hour);
        foreach (var g in groups)
            t.Rows.Add(new List<object?> { g.Day, $"{g.Hour:00}:00", g.Total, g.Missed, Math.Round(100.0 * g.Missed / g.Total, 1) });
        return t;
    }
}

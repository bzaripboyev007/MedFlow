using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.DashboardServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Admin bosh sahifasi: hafta/oy/yil grafigi va umumiy ko'rinish.</summary>
[Collection("db")]
public class DashboardOverviewTests
{
    private readonly TestDatabase _db;
    public DashboardOverviewTests(TestDatabase db) => _db = db;

    private static async Task<Nurse> NurseAsync(MedFlowDbContext db)
    {
        var nurse = new Nurse
        {
            FullName = "Dash Hamshira " + Guid.NewGuid().ToString("N")[..6], Type = NurseType.Adult, Gender = Gender.Female, IsActive = true,
            Phone = "+99890" + Random.Shared.Next(1_000_000, 9_999_999), Specialization = "test",
        };
        db.Nurses.Add(nurse);
        await db.SaveChangesAsync();
        return nurse;
    }

    private static Booking Book(Nurse nurse, string date, int status, string time = "10:00", string type = "adult",
        string service = "clinic", decimal price = 50_000m, bool deleted = false) => new()
    {
        FullName = "Dash " + Guid.NewGuid().ToString("N")[..8], Phone = "+99893" + Random.Shared.Next(1_000_000, 9_999_999),
        PatientType = type, ServiceType = service, NurseId = nurse.Id, BookingDate = date, BookingTime = time,
        StatusId = status, TotalPrice = price, IsDeleted = deleted, CreatedAt = DateTimeOffset.UtcNow,
        NurseAssignedAt = DateTimeOffset.UtcNow,
    };

    [Fact]
    public async Task VisitStats_WeekMonthYear_CountAndRevenue()
    {
        await using var scope = _db.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IDashboardService>();
        var nurse = await NurseAsync(db);
        // 2032-02 - kabisa yili; 2032-02-29 yakshanba
        db.Bookings.AddRange(
            Book(nurse, "2032-02-29", StatusIdConst.FINISHED),
            Book(nurse, "2032-02-23", StatusIdConst.CREATED),           // kelmagan: soni bor, tushumi yo'q
            Book(nurse, "2032-02-24", StatusIdConst.CANCELED),          // hech qayerga kirmaydi
            Book(nurse, "2032-03-01", StatusIdConst.FINISHED),
            Book(nurse, "2032-12-31", StatusIdConst.EXECUTING));
        await db.SaveChangesAsync();

        var week = (await service.GetVisitStatsAsync("week", "2032-02-25"))!;
        Assert.Equal(7, week.Points.Count);
        Assert.Equal(("2032-02-23", "2032-02-29"), (week.From, week.To));
        Assert.Equal((2, 50_000m), (week.TotalCount, week.TotalRevenue));
        Assert.Equal(1, week.Points[^1].Count);

        var month = (await service.GetVisitStatsAsync("month", "2032-02-10"))!;
        Assert.Equal(29, month.Points.Count);
        Assert.Equal(2, month.TotalCount);

        var year = (await service.GetVisitStatsAsync("year", "2032-06-01"))!;
        Assert.Equal(12, year.Points.Count);
        Assert.Equal((4, 150_000m), (year.TotalCount, year.TotalRevenue));
        Assert.Equal(("2032-02-01", 2), (year.Points[1].Date, year.Points[1].Count));
        Assert.Equal(1, year.Points[11].Count);
    }

    [Theory]
    [InlineData("day", null)]
    [InlineData("week", "25.02.2032")]
    public async Task VisitStats_RejectsBadInput(string period, string? date)
    {
        await using var scope = _db.NewScope();
        var service = scope.ServiceProvider.GetRequiredService<IDashboardService>();
        Assert.Null(await service.GetVisitStatsAsync(period, date));
        Assert.False(service.IsValid);
    }

    [Fact]
    public async Task Overview_ReflectsTodaysWork()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var service = sp.GetRequiredService<IDashboardService>();
        var before = await service.GetOverviewAsync();

        var nurse = await NurseAsync(db);
        var today = ClinicClock.Today.ToString("yyyy-MM-dd");
        var yesterday = ClinicClock.Today.AddDays(-1).ToString("yyyy-MM-dd");
        var done = Book(nurse, today, StatusIdConst.FINISHED, "08:00", type: "child");
        var open = Book(nurse, today, StatusIdConst.CREATED, "23:59", service: "home");
        var deleted = Book(nurse, today, StatusIdConst.CREATED, "23:58", deleted: true);
        var stale = Book(nurse, yesterday, StatusIdConst.CREATED);      // kechagi qolib ketgan bron "kutilayotgan" emas
        db.Bookings.AddRange(done, open, deleted, stale);
        var patient = new Patient { FullName = "Yangi Dash", Phone = "+99894" + Random.Shared.Next(1_000_000, 9_999_999), BirthDate = new DateTime(1990, 1, 1), CreatedAt = DateTimeOffset.UtcNow };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();
        var med = await Seed.MedicineAsync(sp);                         // qoldig'i 0
        var course = await Seed.CourseAsync(sp, sessions: 1,
            firstAt: new DateTimeOffset(ClinicClock.Today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
        db.BookingMedicines.Add(new BookingMedicine { BookingId = done.Id, MedicineId = med.Id, NurseId = nurse.Id, Quantity = 1, UnitPrice = 7_000m, TotalPrice = 7_000m, IssuedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var o = await service.GetOverviewAsync();
        Assert.Equal(before.PendingCount + 1, o.PendingCount);
        Assert.Equal(before.HomeCallsCount + 1, o.HomeCallsCount);
        Assert.Equal(before.TodayOpenCount + 2, o.TodayOpenCount);      // bron + seans
        Assert.Equal(before.PatientFlow.Children + 1, o.PatientFlow.Children);
        Assert.Equal(o.PatientFlow.Total, o.PatientFlow.Children + o.PatientFlow.Adults);

        // Chiziqlarning oxirgi nuqtasi kartadagi son bilan bir xil
        Assert.Equal(14, o.Trends.Days.Count);
        Assert.Equal(today, o.Trends.Days[^1]);
        Assert.Equal(o.Summary.TodayBookingsCount, o.Trends.Bookings[^1]);
        Assert.Equal(o.Summary.PatientsCount, o.Trends.Patients[^1]);
        Assert.Equal(o.Summary.TodayRevenue, o.Trends.Revenue[^1]);
        Assert.Equal(before.Trends.NewOrders[^1] + 4, o.Trends.NewOrders[^1]);
        Assert.Equal(before.Trends.Patients[0], o.Trends.Patients[0]);  // o'tmish o'zgarmaydi

        Assert.DoesNotContain(o.TodaySchedule, s => s.Kind == "booking" && s.Id == deleted.Id);
        Assert.Contains(o.TodaySchedule, s => s.Kind == "session" && s.Id == course.Sessions[0].Id && s.Time == "09:00" && s.Service == course.Service.Name);
        Assert.Equal(o.TodaySchedule.Select(s => s.Time).Order(StringComparer.Ordinal), o.TodaySchedule.Select(s => s.Time));

        var order = Assert.Single(o.RecentOrders, r => r.Id == done.Id);
        Assert.Equal((57_000m, "Yakunlandi"), (order.Total, order.Status));
        Assert.DoesNotContain(o.RecentOrders, r => r.Id == deleted.Id);

        Assert.Contains(o.Notifications, n => n.Type == "unconfirmed" && n.RefId == open.Id && n.Name == nurse.FullName);
        Assert.DoesNotContain(o.Notifications, n => n.Type == "unconfirmed" && (n.RefId == stale.Id || n.RefId == deleted.Id));
        Assert.Contains(o.Notifications, n => n.Type == "new-patient" && n.RefId == patient.Id && n.Detail == patient.Phone);
        Assert.Contains(o.Notifications, n => n.Type == "low-stock");
    }
}

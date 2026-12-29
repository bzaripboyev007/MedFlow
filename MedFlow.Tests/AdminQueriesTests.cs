using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.AuditServices.Concrete;
using MedFlow.Application.MedFlowServis.BookingServices.Concrete;
using MedFlow.Application.MedFlowServis.DashboardServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.Application.MedFlowServis.PatientServices;
using MedFlow.Application.MedFlowServis.PatientServices.Concrete;
using MedFlow.Application.MedFlowServis.ReportServices;
using MedFlow.Application.MedFlowServis.SessionServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Admin paneli so'rovlari: hamshiralar statistikasi, dori sarfi hisoboti, audit "Kim" filtri.</summary>
[Collection("db")]
public class AdminQueriesTests
{
    private readonly TestDatabase _db;
    public AdminQueriesTests(TestDatabase db) => _db = db;

    [Theory]
    [InlineData(-30, "orqa sana")]
    [InlineData(-1, "orqa sana")]
    [InlineData(0, null)]
    [InlineData(1, "kelajakda")]
    public async Task CreateNurse_AcceptsOnlyTodayAsStartDate(int daysFromToday, string? expectedError)
    {
        await using var scope = _db.NewScope();
        var service = scope.ServiceProvider.GetRequiredService<INurseService>();

        var nurse = await service.CreateAsync(new CreateNurseRequest
        {
            FullName = "Sana Test", // jinsi aniqlanmaydigan ism
            Type = NurseType.Adult,
            Gender = Gender.Female,
            Phone = "+99890" + Random.Shared.Next(1_000_000, 9_999_999),
            Specialization = "test",
            ExperienceStartDate = ClinicClock.Today.AddDays(daysFromToday).ToDateTime(TimeOnly.MinValue),
            Password = "Test12345",
        });

        if (expectedError is null)
        {
            Assert.NotNull(nurse);
            return;
        }
        Assert.Null(nurse);
        Assert.Contains(service.Errors, e => e.ToString().Contains(expectedError));
    }

    [Fact]
    public async Task PatientsCountAndList_ShowEveryRecordInDatabase()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var dashboard = sp.GetRequiredService<IDashboardService>();
        var before = (await dashboard.GetSummaryAsync(null))!.PatientsCount;

        var tag = "Mehmon" + Guid.NewGuid().ToString("N")[..8];
        var phone = "+99891" + Random.Shared.Next(1_000_000, 9_999_999);
        var nurse = new Nurse
        {
            FullName = "Royxat Hamshira", Type = NurseType.Adult, Gender = Gender.Female, IsActive = true,
            Phone = "+99890" + Random.Shared.Next(1_000_000, 9_999_999), Specialization = "test",
        };
        db.Nurses.Add(nurse);
        db.Patients.Add(new Patient { FullName = tag + " Kartali", Phone = phone, BirthDate = new DateTime(1990, 1, 1), Allergies = "Penitsillin" });
        db.Patients.Add(new Patient { FullName = tag + " Bronsiz", Phone = phone, BirthDate = new DateTime(1991, 1, 1), Allergies = "" });
        await db.SaveChangesAsync();

        Booking Book(string name, string ph, string date, int status = StatusIdConst.FINISHED, bool deleted = false) => new()
        {
            FullName = name, Phone = ph, PatientType = BookingConstants.PatientTypeAdult, ServiceType = "clinic",
            NurseId = nurse.Id, BookingDate = date, BookingTime = "10:00", StatusId = status, IsDeleted = deleted,
        };
        db.Bookings.AddRange(
            Book(tag + " kartali ", phone.TrimStart('+'), "2030-01-01"),          // kartasi bor
            Book(tag + " Ali", phone, "2030-01-02"),
            Book(tag + " ALI", phone, "2030-01-05"),                              // o'sha odam, ikkinchi bron
            Book(tag + " Vali", phone, "2030-01-03", deleted: true),              // o'chirilgan - baribir chiqadi
            Book(tag + " Bekor", phone, "2030-01-04", StatusIdConst.CANCELED));   // bekor qilingan - baribir chiqadi
        await db.SaveChangesAsync();

        // 5 ta bron + bron qilmagan 1 ta karta
        Assert.Equal(before + 6, (await dashboard.GetSummaryAsync(null))!.PatientsCount);

        var patients = sp.GetRequiredService<IPatientService>();
        var page = await patients.SortFilterAsync(new PatientSortFilterRequest { Search = tag });
        Assert.Equal(6, page.TotalCount);
        Assert.Equal(6, page.Items.Count);
        var withCard = Assert.Single(page.Items, p => p.FullName.Trim().EndsWith("kartali"));
        Assert.False(withCard.IsGuest);
        Assert.Equal("Royxat Hamshira", withCard.NurseName);
        Assert.Equal("Yakunlandi", withCard.BookingStatus);
        Assert.False(withCard.BookingDeleted);
        Assert.True(Assert.Single(page.Items, p => p.FullName.EndsWith("Vali")).BookingDeleted);
        Assert.Null(Assert.Single(page.Items, p => p.FullName.EndsWith("Bronsiz")).BookingId);
        Assert.Null(Assert.Single(page.Items, p => p.FullName.EndsWith("Bronsiz")).BookingStatus);
        var ali = page.Items.Where(p => p.FullName.EndsWith("Ali", StringComparison.OrdinalIgnoreCase) && p.IsGuest && !p.FullName.EndsWith("Vali")).ToList();
        Assert.Equal(new[] { "2030-01-02 10:00", "2030-01-05 10:00" }, ali.Select(a => a.BookingAt).Order());
        Assert.All(ali, a => Assert.Equal(new DateTime(2030, 1, 5), a.LastVisitDate));

        // GET /Patients/GetList - xuddi shu yozuvlar, faqat kerakli maydonlar bilan
        var list = (await patients.GetListAsync()).Where(p => p.FullName.StartsWith(tag)).ToList();
        Assert.Equal(6, list.Count);
        var vali = Assert.Single(list, p => p.FullName.EndsWith("Vali"));
        Assert.Equal("O'chirilgan", vali.Status);
        Assert.Equal("2030-01-03 10:00", vali.Date);
        Assert.Equal("Royxat Hamshira", vali.NurseFullName);
        Assert.Equal(phone, vali.Phone);
        Assert.NotNull(vali.Id);
        Assert.Null(vali.Allergies);
        Assert.Equal("Penitsillin", Assert.Single(list, p => p.FullName.Trim().EndsWith("kartali")).Allergies);
        Assert.Equal("Bekor qilindi", Assert.Single(list, p => p.FullName.EndsWith("Bekor")).Status);
        Assert.Null(Assert.Single(list, p => p.FullName.EndsWith("Bronsiz")).Id);

        // Sahifalash ikki manba aralashganda ham to'g'ri: 4 + 2
        var second = await patients.SortFilterAsync(new PatientSortFilterRequest { Search = tag, Page = 2, PageSize = 4 });
        Assert.Equal(2, second.Items.Count);

        // O'chirilgan bron oddiy ro'yxatda yo'q, admin hisobotida bor
        var bookings = sp.GetRequiredService<IBookingService>();
        Assert.DoesNotContain(await bookings.ListAsync(nurse.Id), b => b.IsDeleted);
        Assert.Single(await bookings.ListAsync(nurse.Id, includeDeleted: true), b => b.IsDeleted);
    }

    [Theory]
    [InlineData(0, StatusIdConst.CREATED, false, true)]      // hozirgina bron qilindi
    [InlineData(0, StatusIdConst.EXECUTING, false, true)]
    [InlineData(0, StatusIdConst.FINISHED, false, false)]    // yakunlandi - yana bo'sh
    [InlineData(0, StatusIdConst.CANCELED, false, false)]
    [InlineData(0, StatusIdConst.CREATED, true, false)]      // jurnaldan o'chirilgan
    [InlineData(1, StatusIdConst.CREATED, false, false)]     // ertangi bron bugun band qilmaydi
    [InlineData(-1, StatusIdConst.EXECUTING, false, true)]   // yarim tundan o'tgan muolaja
    [InlineData(-1, StatusIdConst.CREATED, false, false)]    // kecha kelmagan bemor
    public async Task NurseIsBusy_OnlyWhileTodayBookingIsOpen(int dayOffset, int status, bool deleted, bool expected)
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var name = "Band" + Guid.NewGuid().ToString("N")[..8];
        var nurse = new Nurse
        {
            FullName = name, Type = NurseType.Adult, Gender = Gender.Female, IsActive = true,
            Phone = "+99890" + Random.Shared.Next(1_000_000, 9_999_999), Specialization = "test",
        };
        db.Nurses.Add(nurse);
        await db.SaveChangesAsync();
        db.Bookings.Add(new Booking
        {
            FullName = "Bemor", Phone = "+998911112233", PatientType = BookingConstants.PatientTypeAdult, ServiceType = "clinic",
            NurseId = nurse.Id, BookingDate = ClinicClock.Today.AddDays(dayOffset).ToString("yyyy-MM-dd"), BookingTime = "10:00",
            StatusId = status, IsDeleted = deleted,
        });
        await db.SaveChangesAsync();

        var nurses = sp.GetRequiredService<INurseService>();
        var page = await nurses.SortFilterAsync(new NurseSortFilterRequest { Search = name });
        Assert.Equal(expected, Assert.Single(page.Items).IsBusy);
        Assert.Equal(expected, Assert.Single(await nurses.ListAsync(null, null), n => n.Id == nurse.Id).IsBusy);
    }

    [Fact]
    public async Task NurseStats_And_NurseMedicinesReport_ShowTheVisit()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp);
        var med = await Seed.MedicineAsync(sp, price: 10_000m);
        await Seed.BatchAsync(sp, med, qty: 20, expiry: DateTime.Today.AddYears(1));

        var db = sp.GetRequiredService<MedFlowDbContext>();
        var id = setup.Sessions[0].Id;
        var session = await db.Sessions.FirstAsync(s => s.Id == id);
        session.Status = SessionStatus.Arrived;
        await db.SaveChangesAsync();
        await sp.GetRequiredService<ISessionService>().IssueMedicineAsync(id, med.Id, quantity: 2);

        var day = new DateOnly(2031, 5, 6);
        var start = new DateTimeOffset(2031, 5, 6, 9, 0, 0, TimeSpan.Zero);
        session = await db.Sessions.FirstAsync(s => s.Id == id);
        session.ScheduledAt = start;
        session.ActualStartAt = start;
        session.ActualEndAt = start.AddMinutes(45);
        session.Status = SessionStatus.Done;
        await db.SaveChangesAsync();

        var stats = await sp.GetRequiredService<INurseService>().GetDayStatsAsync(day);
        var mine = stats.Single(s => s.NurseId == session.NurseId);
        Assert.Equal(1, mine.Received);
        Assert.Equal(45, mine.WorkedMinutes);
        Assert.Equal("09:00", mine.FirstStart);
        Assert.Equal("09:45", mine.LastEnd);

        // "Onlayn": so'rov yuborsa ko'rinadi, 2 daqiqa jim tursa - yo'q
        NursePresence.Touch(session.NurseId);
        stats = await sp.GetRequiredService<INurseService>().GetDayStatsAsync(day);
        Assert.True(stats.Single(s => s.NurseId == session.NurseId).IsOnline);
        Assert.False(NursePresence.IsOnline(session.NurseId, DateTime.UtcNow.AddMinutes(3)));
        Assert.False(NursePresence.IsOnline(-1));

        var today = ClinicClock.Today;
        var report = await sp.GetRequiredService<IReportService>().BuildAsync("nurse-medicines", today, today);
        var row = report!.Rows.Single(r => Equals(r[3], med.Name));
        Assert.Equal(2, row[4]);
        Assert.Equal(20_000m, row[6]);

        // PriceAtIssue - allaqachon jami summa (narx * soni), qayta ko'paytirilmasin
        var top = await sp.GetRequiredService<IReportService>().BuildAsync("top-medicines", today, today);
        Assert.Equal(20_000m, top!.Rows.Single(r => Equals(r[0], med.Name))[2]);
    }

    [Fact]
    public async Task AuditUsers_ReturnsOnlyStaff()
    {
        await using var scope = _db.NewScope();
        var users = await scope.ServiceProvider.GetRequiredService<IAuditService>().UsersAsync();
        Assert.DoesNotContain(users, u => u.Role == "Patient");
    }
}

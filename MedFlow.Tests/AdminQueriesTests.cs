using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.AuditServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.Application.MedFlowServis.ReportServices;
using MedFlow.Application.MedFlowServis.SessionServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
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

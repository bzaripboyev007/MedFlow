using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.PaymentServices.Concrete;
using MedFlow.Application.MedFlowServis.SessionServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Pul va dori hisoblanadigan oqimlar (haqiqiy PostgreSQL'da).</summary>
[Collection("db")]
public class MoneyAndStockTests
{
    private readonly TestDatabase _db;
    public MoneyAndStockTests(TestDatabase db) => _db = db;

    private static async Task ArriveAsync(IServiceProvider sp, Session s)
    {
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var tracked = await db.Sessions.FirstAsync(x => x.Id == s.Id);
        tracked.Status = SessionStatus.Arrived;
        await db.SaveChangesAsync();
    }

    // ---------- IssueMedicineAsync ----------

    [Fact]
    public async Task Issue_UsesPatientWalletFirst_thenWarehouse_andExternalIsFree()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp);
        var med = await Seed.MedicineAsync(sp, price: 10_000m);
        await Seed.BatchAsync(sp, med, qty: 20, expiry: DateTime.Today.AddYears(1));
        await Seed.WalletAsync(sp, setup.Patient.Id, med.Id, qty: 3, source: WalletSource.External);   // bemor o'zi olib kelgan
        await Seed.WalletAsync(sp, setup.Patient.Id, med.Id, qty: 2, source: WalletSource.Pharmacy);   // dorixonadan shkafga olingan
        await ArriveAsync(sp, setup.Sessions[0]);

        var issues = await sp.GetRequiredService<ISessionService>().IssueMedicineAsync(setup.Sessions[0].Id, med.Id, quantity: 8);

        var svc = sp.GetRequiredService<ISessionService>();
        Assert.True(svc.IsValid, string.Join("; ", svc.Errors.Select(e => e.ErrorResult.ErrorMessage)));
        // 3 External (0 so'm) + 2 Pharmacy-shkaf (2*10 000) + 3 ombordan (3*10 000)
        Assert.Equal(8, issues.Sum(i => i.Quantity));
        Assert.Equal(50_000m, issues.Sum(i => i.PriceAtIssue));

        var db = sp.GetRequiredService<MedFlowDbContext>();
        db.ChangeTracker.Clear();
        Assert.Equal(17, (await db.MedicineBatches.SingleAsync(b => b.MedicineId == med.Id)).RemainingQty);
        Assert.All(await db.WalletEntries.Where(w => w.PatientId == setup.Patient.Id).ToListAsync(), w => Assert.Equal(0, w.RemainingQty));
    }

    [Fact]
    public async Task Issue_TakesEarliestExpiryBatchFirst_andSkipsExpired()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp);
        var med = await Seed.MedicineAsync(sp);
        var expired = await Seed.BatchAsync(sp, med, 50, DateTime.Today.AddDays(-1));
        var soon = await Seed.BatchAsync(sp, med, 5, DateTime.Today.AddDays(30));
        var late = await Seed.BatchAsync(sp, med, 5, DateTime.Today.AddDays(300));
        await ArriveAsync(sp, setup.Sessions[0]);

        var svc = sp.GetRequiredService<ISessionService>();
        var issues = await svc.IssueMedicineAsync(setup.Sessions[0].Id, med.Id, quantity: 7);

        Assert.True(svc.IsValid);
        Assert.Equal(7, issues.Sum(i => i.Quantity));
        var db = sp.GetRequiredService<MedFlowDbContext>();
        db.ChangeTracker.Clear();
        Assert.Equal(50, (await db.MedicineBatches.FindAsync(expired.Id))!.RemainingQty); // muddati o'tgani tegilmaydi
        Assert.Equal(0, (await db.MedicineBatches.FindAsync(soon.Id))!.RemainingQty);      // avval yaqin muddatli
        Assert.Equal(3, (await db.MedicineBatches.FindAsync(late.Id))!.RemainingQty);
    }

    [Fact]
    public async Task Issue_NotEnoughStock_failsAndChangesNothing()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp);
        var med = await Seed.MedicineAsync(sp);
        var batch = await Seed.BatchAsync(sp, med, 4, DateTime.Today.AddYears(1));
        var wallet = await Seed.WalletAsync(sp, setup.Patient.Id, med.Id, 2, WalletSource.Pharmacy);
        await ArriveAsync(sp, setup.Sessions[0]);

        var svc = sp.GetRequiredService<ISessionService>();
        var issues = await svc.IssueMedicineAsync(setup.Sessions[0].Id, med.Id, quantity: 10); // 2 shkaf + 4 ombor = 6 < 10

        Assert.False(svc.IsValid);
        Assert.Empty(issues);
        var db = sp.GetRequiredService<MedFlowDbContext>();
        db.ChangeTracker.Clear();
        Assert.Equal(4, (await db.MedicineBatches.FindAsync(batch.Id))!.RemainingQty);
        Assert.Equal(2, (await db.WalletEntries.FindAsync(wallet.Id))!.RemainingQty); // shkaf ham kamaymagan
        Assert.Empty(await db.MedicineIssues.Where(i => i.MedicineId == med.Id).ToListAsync());
    }

    [Fact]
    public async Task Issue_BeforeArrival_isRejected()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp);
        var med = await Seed.MedicineAsync(sp);
        await Seed.BatchAsync(sp, med, 10, DateTime.Today.AddYears(1));

        var svc = sp.GetRequiredService<ISessionService>();
        await svc.IssueMedicineAsync(setup.Sessions[0].Id, med.Id, 1); // seans hali Pending

        Assert.False(svc.IsValid);
    }

    // ---------- 1.3: parallel so'rovlar ----------

    [Fact]
    public async Task Issue_TwoParallelRequestsForLastUnits_onlyOneSucceeds_stockNeverNegative()
    {
        // Ikki xil bemor (ikkita seans) bir vaqtda ombordagi oxirgi 5 donani so'raydi.
        var a = await SetupParallelAsync();
        var b = await SetupParallelAsync(a.med);

        async Task<bool> TryIssue(Seed.CourseSetup s)
        {
            await using var scope = _db.NewScope();
            var svc = scope.ServiceProvider.GetRequiredService<ISessionService>();
            try
            {
                var res = await svc.IssueMedicineAsync(s.Sessions[0].Id, a.med.Id, 5);
                return svc.IsValid && res.Sum(i => i.Quantity) == 5;
            }
            catch (DbUpdateConcurrencyException)
            {
                return false; // API'da middleware buni 409 ga aylantiradi
            }
        }

        var results = await Task.WhenAll(TryIssue(a.setup), TryIssue(b.setup));

        Assert.Equal(1, results.Count(r => r));
        await using var scope = _db.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
        var remaining = await db.MedicineBatches.Where(x => x.MedicineId == a.med.Id).SumAsync(x => x.RemainingQty);
        Assert.Equal(0, remaining);
        Assert.Equal(5, await db.MedicineIssues.Where(i => i.MedicineId == a.med.Id).SumAsync(i => i.Quantity));
    }

    private async Task<(Seed.CourseSetup setup, Medicine med)> SetupParallelAsync(Medicine? med = null)
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp);
        if (med is null)
        {
            med = await Seed.MedicineAsync(sp);
            await Seed.BatchAsync(sp, med, 5, DateTime.Today.AddYears(1));
        }
        await ArriveAsync(sp, setup.Sessions[0]);
        return (setup, med);
    }

    // ---------- Missed + qayta rejalashtirish ----------

    [Fact]
    public async Task MarkMissed_ShiftsLaterSessions_keepsMissedOne_andNotifiesPatient()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        // Kurs 3 kun oldin boshlangan: 2-seans (kecha-oldin) haqiqatan o'tib ketgan
        var firstAt = new DateTimeOffset(ClinicClock.Today.AddDays(-3).ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
        var setup = await Seed.CourseAsync(sp, sessions: 4, firstAt: firstAt);
        var before = setup.Sessions.Select(s => s.ScheduledAt).ToList();

        var svc = sp.GetRequiredService<ISessionService>();
        await svc.MarkMissedAsync(setup.Sessions[1].Id);
        Assert.True(svc.IsValid, string.Join("; ", svc.Errors.Select(e => e.ErrorResult.ErrorMessage)));

        var db = sp.GetRequiredService<MedFlowDbContext>();
        db.ChangeTracker.Clear();
        var after = await db.Sessions.Where(s => s.CourseId == setup.Course.Id).OrderBy(s => s.SeqNo).ToListAsync();
        Assert.Equal(SessionStatus.Pending, after[0].Status);
        Assert.Equal(before[0], after[0].ScheduledAt);                // oldingisi o'zgarmaydi
        Assert.Equal(SessionStatus.Missed, after[1].Status);
        Assert.Equal(before[1], after[1].ScheduledAt);                // o'tkazib yuborilgani joyida qoladi
        Assert.True(after[2].ScheduledAt > before[2]);                // keyingilari suriladi
        Assert.True(after[3].ScheduledAt > before[3]);
        Assert.Equal(after[2].ScheduledAt - before[2], after[3].ScheduledAt - before[3]); // blok bir xil suriladi
        Assert.Contains(_db.Notifications.Messages, m => m.Contains("surildi"));
    }

    [Fact]
    public async Task MarkMissed_FutureSession_IsRejected()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp); // seanslar 2 kundan keyin

        var svc = sp.GetRequiredService<ISessionService>();
        await svc.MarkMissedAsync(setup.Sessions[0].Id);

        Assert.False(svc.IsValid);
        var db = sp.GetRequiredService<MedFlowDbContext>();
        db.ChangeTracker.Clear();
        Assert.Equal(SessionStatus.Pending, (await db.Sessions.FirstAsync(s => s.Id == setup.Sessions[0].Id)).Status);
    }

    [Fact]
    public async Task MarkMissed_OnlyFromPending()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp);
        await ArriveAsync(sp, setup.Sessions[0]);

        var svc = sp.GetRequiredService<ISessionService>();
        await svc.MarkMissedAsync(setup.Sessions[0].Id);

        Assert.False(svc.IsValid);
    }

    // ---------- PaymentService ----------

    [Fact]
    public async Task Payment_ChargesOnlyCompletedSessions_plusMedicine_plusHomeTransport()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp, sessions: 3, location: LocationType.Home, pricePerSession: 100_000m);
        var med = await Seed.MedicineAsync(sp, price: 10_000m);
        await Seed.BatchAsync(sp, med, 10, DateTime.Today.AddYears(1));
        await ArriveAsync(sp, setup.Sessions[0]);
        await sp.GetRequiredService<ISessionService>().IssueMedicineAsync(setup.Sessions[0].Id, med.Id, 2);

        // 2 ta seans bajarilgan, 1 tasi Missed; kurs yakunlangan
        var db = sp.GetRequiredService<MedFlowDbContext>();
        db.ChangeTracker.Clear();
        var sessions = await db.Sessions.Where(s => s.CourseId == setup.Course.Id).OrderBy(s => s.SeqNo).ToListAsync();
        sessions[0].Status = SessionStatus.Done;
        sessions[1].Status = SessionStatus.Done;
        sessions[2].Status = SessionStatus.Missed;
        var course = await db.Courses.FirstAsync(c => c.Id == setup.Course.Id);
        course.Status = CourseStatus.Done;
        course.CompletedSessions = 2;
        await db.SaveChangesAsync();

        var pay = sp.GetRequiredService<IPaymentService>();
        var dto = await pay.CreateForCourseAsync(setup.Course.Id, PaymentMethod.Cash);

        Assert.True(pay.IsValid, string.Join("; ", pay.Errors.Select(e => e.ErrorResult.ErrorMessage)));
        Assert.Equal(200_000m, dto!.ServiceAmount);     // 2 * 100 000 (Missed hisobga kirmaydi)
        Assert.Equal(20_000m, dto.MedicineAmount);      // 2 * 10 000
        Assert.Equal(25_000m, dto.TransportAmount);     // uyga chaqiruv
        Assert.Equal(245_000m, dto.TotalAmount);
    }

    [Fact]
    public async Task Payment_CannotBeCreatedTwice_orBeforeCourseIsDone()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp);

        var pay = sp.GetRequiredService<IPaymentService>();
        await pay.CreateForCourseAsync(setup.Course.Id, PaymentMethod.Cash); // kurs hali Active
        Assert.False(pay.IsValid);

        var db = sp.GetRequiredService<MedFlowDbContext>();
        var course = await db.Courses.FirstAsync(c => c.Id == setup.Course.Id);
        course.Status = CourseStatus.Done;
        await db.SaveChangesAsync();

        await using var scope2 = _db.NewScope();
        var pay2 = scope2.ServiceProvider.GetRequiredService<IPaymentService>();
        Assert.NotNull(await pay2.CreateForCourseAsync(setup.Course.Id, PaymentMethod.Cash));
        await using var scope3 = _db.NewScope();
        var pay3 = scope3.ServiceProvider.GetRequiredService<IPaymentService>();
        await pay3.CreateForCourseAsync(setup.Course.Id, PaymentMethod.Cash);
        Assert.False(pay3.IsValid);
    }
}

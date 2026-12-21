using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.DataLayer.Repository.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Kunlik fon ishi bir kunda faqat bir marta "egallanadi" (haqiqiy PostgreSQL'da).</summary>
[Collection("db")]
public class DailyJobTests
{
    private readonly TestDatabase _db;
    public DailyJobTests(TestDatabase db) => _db = db;

    [Fact]
    public async Task TryClaimDailyJob_FirstCallWins_SecondIsRejected_NextDayIsFree()
    {
        await using var scope = _db.NewScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var name = "test-" + Guid.NewGuid().ToString("N");
        var day = ClinicClock.Today;

        Assert.True(await uow.TryClaimDailyJobAsync(name, day));
        Assert.False(await uow.TryClaimDailyJobAsync(name, day));
        Assert.True(await uow.TryClaimDailyJobAsync(name, day.AddDays(1)));

        var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
        var days = await db.Set<MedFlow.Domain.Entities.JobRun>().Where(j => j.Name == name).OrderBy(j => j.RunDate).Select(j => j.RunDate).ToListAsync();
        Assert.Equal(new[] { day.ToDateTime(TimeOnly.MinValue), day.AddDays(1).ToDateTime(TimeOnly.MinValue) }, days);
    }
}

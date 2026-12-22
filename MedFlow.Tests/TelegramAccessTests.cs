using MedFlow.Application.MedFlowServis.SessionServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>
/// Telegram tugmalari (seansni ko'chirish) faqat shu bemorning raqamiga bog'langan chatdan ishlaydi.
/// Bog'lanish faqat foydalanuvchining o'z kontakti bilan bo'ladi (TelegramBotPollingService).
/// </summary>
[Collection("db")]
public class TelegramAccessTests
{
    private readonly TestDatabase _db;
    public TelegramAccessTests(TestDatabase db) => _db = db;

    [Fact]
    public async Task Postpone_FromForeignOrUnlinkedChat_IsRejected_OwnChatPasses()
    {
        await using var scope = _db.NewScope();
        var sp = scope.ServiceProvider;
        var setup = await Seed.CourseAsync(sp, firstAt: DateTimeOffset.UtcNow.AddDays(3));
        var db = sp.GetRequiredService<MedFlowDbContext>();

        var ownChat = Random.Shared.NextInt64(1_000_000, long.MaxValue / 2);
        var foreignChat = ownChat + 1;
        db.AddRange(
            new TelegramLink { PhoneNumber = setup.Patient.Phone, ChatId = ownChat, LinkedAt = DateTimeOffset.UtcNow },
            new TelegramLink { PhoneNumber = "+998990000001", ChatId = foreignChat, LinkedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var sessionId = setup.Sessions[0].Id;
        var sessions = sp.GetRequiredService<ISessionService>();

        Assert.Equal("Seans topilmadi.", await sessions.PostponeFromTelegramAsync(sessionId, foreignChat));
        Assert.Equal("Seans topilmadi.", await sessions.PostponeFromTelegramAsync(sessionId, ownChat + 2)); // bog'lanmagan chat

        var own = await sp.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope().ServiceProvider
            .GetRequiredService<ISessionService>().PostponeFromTelegramAsync(sessionId, ownChat);
        Assert.NotEqual("Seans topilmadi.", own);
    }
}

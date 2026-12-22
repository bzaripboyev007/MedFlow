using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.AuthServices;
using MedFlow.Application.MedFlowServis.AuthServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Telegram Mini App: initData imzosini tekshirish va u orqali parolsiz kirish.</summary>
[Collection("db")]
public class TelegramMiniAppTests
{
    private const string Token = TestDatabase.TelegramBotToken;
    private readonly TestDatabase _db;
    public TelegramMiniAppTests(TestDatabase db) => _db = db;

    private static Dictionary<string, string> Fields(long userId, DateTimeOffset authDate) => new()
    {
        ["query_id"] = "AAHdF6IQAAAAAN0XohDhrOrc",
        ["user"] = $"{{\"id\":{userId},\"first_name\":\"Ali + Vali\",\"username\":\"ali\",\"language_code\":\"uz\"}}",
        ["auth_date"] = authDate.ToUnixTimeSeconds().ToString(),
    };

    [Fact]
    public void Validate_AcceptsGenuine_RejectsTamperedForeignOrOld()
    {
        var now = DateTimeOffset.UtcNow;
        var genuine = TelegramInitData.Sign(Fields(777, now.AddMinutes(-1)), Token);

        Assert.Equal(777, TelegramInitData.Validate(genuine, Token, now));

        // Boshqa odamning id si qo'yilsa imzo buziladi
        var tampered = genuine.Replace("%22id%22%3A777", "%22id%22%3A778");
        Assert.NotEqual(genuine, tampered);
        Assert.Null(TelegramInitData.Validate(tampered, Token, now));

        // Boshqa bot tokeni bilan imzolangan
        Assert.Null(TelegramInitData.Validate(TelegramInitData.Sign(Fields(777, now), "999:OTHER"), Token, now));

        // Eskirgan (1 soatdan ko'p)
        Assert.Null(TelegramInitData.Validate(TelegramInitData.Sign(Fields(777, now.AddHours(-2)), Token), Token, now));

        // hash yo'q, bo'sh, token sozlanmagan
        Assert.Null(TelegramInitData.Validate(genuine[..genuine.IndexOf("&hash=", StringComparison.Ordinal)], Token, now));
        Assert.Null(TelegramInitData.Validate("", Token, now));
        Assert.Null(TelegramInitData.Validate(genuine, null, now));
    }

    private async Task<(int NurseId, string Phone)> NewNurseAsync(bool active = true)
    {
        await using var scope = _db.NewScope();
        var nurse = await scope.ServiceProvider.GetRequiredService<INurseService>().CreateAsync(new CreateNurseRequest
        {
            FullName = "Test Xodim", Type = NurseType.Adult, Gender = Gender.Female,
            Phone = "+99893" + Random.Shared.Next(1_000_000, 9_999_999), Specialization = "test",
            ExperienceStartDate = ClinicClock.Today.ToDateTime(TimeOnly.MinValue), Password = "Parol12345",
        });

        if (!active)
        {
            var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
            await db.Nurses.Where(n => n.Id == nurse!.Id).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsActive, false));
        }

        return (nurse!.Id, nurse.Phone);
    }

    private async Task<long> LinkAsync(string phone)
    {
        await using var scope = _db.NewScope();
        var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
        var chatId = Random.Shared.NextInt64(1_000_000, long.MaxValue / 2);
        db.Add(new TelegramLink { PhoneNumber = phone, ChatId = chatId, LinkedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        return chatId;
    }

    private async Task<(AuthResultDto? Result, string? Error)> TelegramLoginAsync(string initData)
    {
        await using var scope = _db.NewScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        var result = await auth.TelegramLoginAsync(new TelegramLoginRequest { InitData = initData });
        return (result, auth.Errors.Select(e => e.ErrorResult.ErrorMessage).FirstOrDefault());
    }

    [Fact]
    public async Task LinkedNurse_LogsIn_WithoutPassword()
    {
        var (nurseId, phone) = await NewNurseAsync();
        var chatId = await LinkAsync(phone);

        var (result, error) = await TelegramLoginAsync(TelegramInitData.Sign(Fields(chatId, DateTimeOffset.UtcNow), Token));

        Assert.Null(error);
        Assert.NotNull(result);
        Assert.Equal("Nurse", result!.Panel);
        Assert.Equal(nurseId, result.LinkedNurseId);
        Assert.False(string.IsNullOrEmpty(result.AccessToken));
        Assert.False(string.IsNullOrEmpty(result.RefreshToken));
    }

    [Fact]
    public async Task ForgedOrUnlinkedOrInactiveOrNotNurse_AreRejected()
    {
        // Soxta imzo: haqiqiy bog'langan chat id si bo'lsa ham kira olmaydi
        var (_, phone) = await NewNurseAsync();
        var chatId = await LinkAsync(phone);
        var (forged, forgedError) = await TelegramLoginAsync(TelegramInitData.Sign(Fields(chatId, DateTimeOffset.UtcNow), "999:OTHER"));
        Assert.Null(forged);
        Assert.Contains("tasdiqlanmadi", forgedError);

        // Raqami botga ulanmagan Telegram foydalanuvchi
        var (unlinked, unlinkedError) = await TelegramLoginAsync(TelegramInitData.Sign(Fields(chatId + 1, DateTimeOffset.UtcNow), Token));
        Assert.Null(unlinked);
        Assert.Contains("/start", unlinkedError);

        // Raqam ulangan, lekin MedFlow'da hisob yo'q
        var strangerChat = await LinkAsync("+99890" + Random.Shared.Next(1_000_000, 9_999_999));
        var (noAccount, noAccountError) = await TelegramLoginAsync(TelegramInitData.Sign(Fields(strangerChat, DateTimeOffset.UtcNow), Token));
        Assert.Null(noAccount);
        Assert.Contains("faqat hamshiralar", noAccountError);

        // Bemor: Mini App faqat hamshiralar uchun - parol bilan saytdan kiradi
        var patientPhone = "+99891" + Random.Shared.Next(1_000_000, 9_999_999);
        await using (var scope = _db.NewScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
            db.Add(new User { Role = UserRole.Patient, FullName = "Test Bemor", PhoneNumber = patientPhone, PasswordHash = "hash:x", CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        var patientChat = await LinkAsync(patientPhone);
        var (patient, patientError) = await TelegramLoginAsync(TelegramInitData.Sign(Fields(patientChat, DateTimeOffset.UtcNow), Token));
        Assert.Null(patient);
        Assert.Contains("faqat hamshiralar", patientError);

        // Ishdan bo'shatilgan hamshira
        var (_, inactivePhone) = await NewNurseAsync(active: false);
        var inactiveChat = await LinkAsync(inactivePhone);
        var (inactive, inactiveError) = await TelegramLoginAsync(TelegramInitData.Sign(Fields(inactiveChat, DateTimeOffset.UtcNow), Token));
        Assert.Null(inactive);
        Assert.Contains("faolsizlantirilgan", inactiveError);
    }
}

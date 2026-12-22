using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.AuthServices;
using MedFlow.Application.MedFlowServis.AuthServices.Concrete;
using MedFlow.Application.MedFlowServis.NurseServices;
using MedFlow.Application.MedFlowServis.NurseServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Kirish, blokirovka, refresh token almashinuvi va parol almashganda sessiyalarning yopilishi.</summary>
[Collection("db")]
public class AuthTests
{
    private const string Password = "Parol12345";
    private readonly TestDatabase _db;
    public AuthTests(TestDatabase db) => _db = db;

    /// <summary>Kirish hisobi bor hamshira (ism jinsi aniqlanmaydigan, sana - bugun).</summary>
    private async Task<(int NurseId, string Phone)> NewStaffAsync()
    {
        await using var scope = _db.NewScope();
        var nurse = await scope.ServiceProvider.GetRequiredService<INurseService>().CreateAsync(new CreateNurseRequest
        {
            FullName = "Test Xodim", Type = NurseType.Adult, Gender = Gender.Female,
            Phone = "+99893" + Random.Shared.Next(1_000_000, 9_999_999), Specialization = "test",
            ExperienceStartDate = ClinicClock.Today.ToDateTime(TimeOnly.MinValue), Password = Password,
        });
        return (nurse!.Id, nurse.Phone);
    }

    private async Task<(AuthResultDto? Result, IAuthService Service)> LoginAsync(string phone, string password)
    {
        await using var scope = _db.NewScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        return (await auth.LoginAsync(new LoginRequest { PhoneNumber = phone, Password = password }), auth);
    }

    private async Task<(AuthResultDto? Result, IAuthService Service)> RefreshAsync(string token)
    {
        await using var scope = _db.NewScope();
        var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
        return (await auth.RefreshAsync(new RefreshRequest { RefreshToken = token }), auth);
    }

    [Fact]
    public async Task Login_WrongPassword_And_UnknownPhone_GiveSameError()
    {
        var (_, phone) = await NewStaffAsync();

        var (wrong, s1) = await LoginAsync(phone, "Notogri123");
        var (unknown, s2) = await LoginAsync("+998930000001", Password);

        Assert.Null(wrong);
        Assert.Null(unknown);
        // Javobdan raqam ro'yxatdan o'tganini bilib bo'lmasin
        Assert.Equal(s1.Errors.Single().ToString(), s2.Errors.Single().ToString());

        var (ok, _) = await LoginAsync(phone, Password);
        Assert.False(string.IsNullOrEmpty(ok?.AccessToken));
        Assert.False(string.IsNullOrEmpty(ok?.RefreshToken));
    }

    [Fact]
    public async Task Login_TooManyFailures_LocksAccount_EvenForCorrectPassword()
    {
        var (_, phone) = await NewStaffAsync();
        for (var i = 0; i < AuthConstants.MaxFailedLoginAttempts; i++)
        {
            Assert.Null((await LoginAsync(phone, "Notogri123")).Result);
        }

        var (locked, service) = await LoginAsync(phone, Password);
        Assert.Null(locked);
        Assert.Contains(service.Errors, e => e.ToString().Contains("bloklangan"));
    }

    [Fact]
    public async Task Refresh_RotatesToken_And_OldTokenIsRejected()
    {
        var (_, phone) = await NewStaffAsync();
        var first = (await LoginAsync(phone, Password)).Result!;

        var second = (await RefreshAsync(first.RefreshToken)).Result;
        Assert.NotNull(second);
        Assert.NotEqual(first.RefreshToken, second!.RefreshToken);

        // Ishlatilgan token qayta ishlamaydi, yangisi ishlaydi
        Assert.Null((await RefreshAsync(first.RefreshToken)).Result);
        Assert.NotNull((await RefreshAsync(second.RefreshToken)).Result);
    }

    [Fact]
    public async Task ChangePassword_ClosesOldSessions()
    {
        var (nurseId, phone) = await NewStaffAsync();
        var session = (await LoginAsync(phone, Password)).Result!;

        string stampBefore;
        await using (var scope = _db.NewScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
            stampBefore = (await db.Users.AsNoTracking().SingleAsync(u => u.LinkedNurseId == nurseId)).SecurityStamp;
            Assert.True(await scope.ServiceProvider.GetRequiredService<INurseService>().ChangePasswordAsync(nurseId, "YangiParol123"));
        }

        Assert.Null((await RefreshAsync(session.RefreshToken)).Result);
        Assert.Null((await LoginAsync(phone, Password)).Result);
        Assert.NotNull((await LoginAsync(phone, "YangiParol123")).Result);

        await using (var scope = _db.NewScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MedFlowDbContext>();
            // Stamp o'zgardi - eski access token ham OnTokenValidated'da rad etiladi
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.LinkedNurseId == nurseId);
            Assert.NotEqual(stampBefore, user.SecurityStamp);

            // Audit logga parol hash ham, sessiya belgisi ham yozilmaydi
            var audit = await db.AuditLogs.AsNoTracking()
                .Where(a => a.Entity == "User" && a.EntityId == user.Id.ToString())
                .Select(a => a.Changes).ToListAsync();
            Assert.NotEmpty(audit);
            Assert.All(audit, changes =>
            {
                Assert.DoesNotContain("PasswordHash", changes);
                Assert.DoesNotContain("SecurityStamp", changes);
                Assert.DoesNotContain(user.SecurityStamp, changes);
            });
        }
    }

    [Fact]
    public async Task DeactivatedNurse_CannotLogin_AndLosesSessions()
    {
        var (nurseId, phone) = await NewStaffAsync();
        var session = (await LoginAsync(phone, Password)).Result!;

        await using (var scope = _db.NewScope())
        {
            var nurses = scope.ServiceProvider.GetRequiredService<INurseService>();
            Assert.NotNull(await nurses.UpdateAsync(nurseId, new UpdateNurseRequest
            {
                FullName = "Test Xodim", Phone = phone, Specialization = "test", IsActive = false,
            }));
        }

        Assert.Null((await RefreshAsync(session.RefreshToken)).Result);
        var (login, service) = await LoginAsync(phone, Password);
        Assert.Null(login);
        Assert.Contains(service.Errors, e => e.ToString().Contains("faolsizlantirilgan"));
    }
}

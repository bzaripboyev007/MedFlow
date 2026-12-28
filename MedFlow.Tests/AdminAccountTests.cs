using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.AuthServices;
using MedFlow.Application.MedFlowServis.AuthServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedFlow.Tests;

/// <summary>Adminni o'chirish: kirish yopiladi, raqam bo'shaydi, tizim adminsiz qolmaydi.</summary>
[Collection("db")]
public class AdminAccountTests
{
    private const string Password = "Parol12345";
    private readonly TestDatabase _db;
    public AdminAccountTests(TestDatabase db) => _db = db;

    private async Task<T> WithAsync<TService, T>(Func<TService, Task<T>> action) where TService : notnull
    {
        await using var scope = _db.NewScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private async Task<(long Id, string Phone, AuthResultDto Auth)> NewAdminAsync(string? phone = null)
    {
        phone ??= "+99894" + Random.Shared.Next(1_000_000, 9_999_999);
        var auth = await WithAsync<IAuthService, AuthResultDto?>(s => s.RegisterAdminAsync(
            new RegisterAdminRequest { FullName = "Test Admin", PhoneNumber = phone, Password = Password }, true, false));
        Assert.NotNull(auth);
        var id = await WithAsync<MedFlowDbContext, long>(db => db.Users.Where(u => u.PhoneNumber == phone).Select(u => u.Id).SingleAsync());
        return (id, phone, auth!);
    }

    private Task<(List<AdminDto>? List, string Errors)> RemoveAsync(long id, long callerId)
        => WithAsync<IAdminService, (List<AdminDto>?, string)>(async s =>
        {
            var list = await s.RemoveAsync(id, callerId);
            return (list, string.Join("; ", s.Errors.Select(e => e.ToString())));
        });

    [Fact]
    public async Task Remove_ClosesAccess_KeepsName_And_FreesPhone()
    {
        var me = await NewAdminAsync();
        var other = await NewAdminAsync();
        var oldStamp = await WithAsync<MedFlowDbContext, string>(db => db.Users.Where(u => u.Id == other.Id).Select(u => u.SecurityStamp).SingleAsync());

        var (list, errors) = await RemoveAsync(other.Id, me.Id);

        Assert.Equal("", errors);
        Assert.DoesNotContain(list!, a => a.Id == other.Id);
        Assert.True(list!.Single(a => a.Id == me.Id).IsMe);

        Assert.Null(await WithAsync<IAuthService, AuthResultDto?>(s => s.LoginAsync(new LoginRequest { PhoneNumber = other.Phone, Password = Password })));
        Assert.Null(await WithAsync<IAuthService, AuthResultDto?>(s => s.RefreshAsync(new RefreshRequest { RefreshToken = other.Auth.RefreshToken })));

        var row = await WithAsync<MedFlowDbContext, MedFlow.Domain.Entities.User>(db => db.Users.AsNoTracking().SingleAsync(u => u.Id == other.Id));
        Assert.Equal("Test Admin", row.FullName);
        Assert.Equal(UserRole.RemovedAdmin, row.Role);
        Assert.NotEqual(oldStamp, row.SecurityStamp); // eski access token darhol rad etiladi

        // Xuddi shu raqam yana admin bo'la oladi
        var again = await NewAdminAsync(other.Phone);
        Assert.NotEqual(other.Id, again.Id);
    }

    [Fact]
    public async Task Remove_RejectsSelf_NonAdmins_And_RemovedCaller()
    {
        var me = await NewAdminAsync();
        var other = await NewAdminAsync();

        Assert.Contains("O'zingizni", (await RemoveAsync(me.Id, me.Id)).Errors);

        // Bemor yoki hamshira hisobini bu yo'l bilan o'chirib bo'lmaydi
        var patientId = await WithAsync<MedFlowDbContext, long>(async db =>
        {
            var user = new MedFlow.Domain.Entities.User
            {
                Role = UserRole.Patient, FullName = "Test Bemor", PhoneNumber = "+99895" + Random.Shared.Next(1_000_000, 9_999_999),
                PasswordHash = "x", CreatedAt = DateTimeOffset.UtcNow
            };
            db.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });
        Assert.Contains("topilmadi", (await RemoveAsync(patientId, me.Id)).Errors);

        await RemoveAsync(other.Id, me.Id);
        Assert.Contains("faqat Admin", (await RemoveAsync(me.Id, other.Id)).Errors);
    }

    [Fact]
    public async Task TwoAdminsRemovingEachOther_OnlyOneSucceeds()
    {
        var a = await NewAdminAsync();
        var b = await NewAdminAsync();

        var results = await Task.WhenAll(RemoveAsync(a.Id, b.Id), RemoveAsync(b.Id, a.Id));

        Assert.Single(results, r => r.List is not null);
    }

    [Fact]
    public void RemovedAdmin_HasNoPermissions()
    {
        var user = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, nameof(UserRole.RemovedAdmin)) }, "test"));
        Assert.DoesNotContain(PermissionCode.All, code => RolePermissions.Has(user, code));
    }
}

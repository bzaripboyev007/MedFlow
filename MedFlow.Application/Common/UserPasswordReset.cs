using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.Common;

/// <summary>
/// Admin tomonidan parolni almashtirishning umumiy qismi (bemor va hamshira uchun bir xil).
/// SaveChangesAsync chaqirmaydi - chaqiruvchi saqlaydi.
/// </summary>
public static class UserPasswordReset
{
    public static string NewSecurityStamp() => Guid.NewGuid().ToString("N");

    /// <summary>Foydalanuvchining barcha faol refresh tokenlarini bekor qiladi va access tokenlarini yaroqsiz qiladi.</summary>
    public static async Task RevokeAllSessionsAsync(IUnitOfWork uow, User user, CancellationToken ct)
    {
        user.SecurityStamp = NewSecurityStamp();
        uow.Users.Update(user);

        var activeTokens = await uow.RefreshTokens.Query()
            .Where(r => r.UserId == user.Id && r.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var token in activeTokens)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
            uow.RefreshTokens.Update(token);
        }
    }

    public static async Task ApplyAsync(IUnitOfWork uow, IPasswordHasher passwordHasher, User user, string newPassword, CancellationToken ct)
    {
        // Faqat BCrypt xeshi saqlanadi: parol hech qachon ochiq matnda yozilmaydi.
        user.PasswordHash = passwordHasher.Hash(newPassword);
        // Eski access tokenlar ham darhol yaroqsiz bo'lsin (JwtBearer OnTokenValidated tekshiradi).
        user.SecurityStamp = NewSecurityStamp();

        // Yangi parol bilan darhol kira olsin: noto'g'ri urinishlar tufayli qo'yilgan blok ham olinadi.
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        uow.Users.Update(user);

        // Eski sessiyalar yopiladi: eski parol bilan olingan refresh token endi ishlamaydi.
        var activeTokens = await uow.RefreshTokens.Query()
            .Where(r => r.UserId == user.Id && r.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var token in activeTokens)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
            uow.RefreshTokens.Update(token);
        }
    }
}

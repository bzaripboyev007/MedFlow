using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.AuthServices.Concrete;

/// <summary>Admin hisoblari: ro'yxat va o'chirish. Yangi admin - AuthService.RegisterAdminAsync.</summary>
public class AdminService : StatusGenericHandler, IAdminService
{
    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _passwordHasher;

    public AdminService(IUnitOfWork uow, IPasswordHasher passwordHasher)
    {
        _uow = uow;
        _passwordHasher = passwordHasher;
    }

    public Task<List<AdminDto>> ListAsync(long callerId, CancellationToken ct = default)
        => _uow.Users.Query()
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Admin)
            .OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Select(u => new AdminDto
            {
                Id = u.Id,
                FullName = u.FullName,
                PhoneNumber = u.PhoneNumber,
                LastLoginAt = u.LastLoginAt,
                IsMe = u.Id == callerId
            })
            .ToListAsync(ct);

    public async Task<List<AdminDto>?> RemoveAsync(long id, long callerId, CancellationToken ct = default)
    {
        if (id == callerId)
        {
            AddError("O'zingizni o'chira olmaysiz. Buni boshqa admin qilishi kerak.");
            return null;
        }

        var error = await _uow.ExecuteInTransactionAsync<string?>(async () =>
        {
            // Ikki admin bir vaqtda bir-birini o'chirsa, tizim adminsiz qolardi: navbat bilan bajariladi
            // va so'rov yuborganning hali ham admin ekani qulf ichida qayta tekshiriladi.
            await _uow.AcquireRecordLockAsync("admin-accounts", 0, ct);

            if (!await _uow.Users.Query().AnyAsync(u => u.Id == callerId && u.Role == UserRole.Admin, ct))
            {
                return "Bu amal faqat Admin roli uchun.";
            }

            var user = await _uow.Users.Query().FirstOrDefaultAsync(u => u.Id == id && u.Role == UserRole.Admin, ct);
            if (user is null)
            {
                return "Admin topilmadi. U allaqachon o'chirilgan bo'lishi mumkin.";
            }

            // Yozuv o'chirilmaydi: audit logda uning ismi qolishi kerak. Telefon bo'shatiladi - shu raqam
            // keyin yana admin, hamshira yoki bemor sifatida ro'yxatdan o'ta olsin.
            user.Role = UserRole.RemovedAdmin;
            user.PhoneNumber = $"removed-{user.Id}";
            user.PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString("N"));
            await UserPasswordReset.RevokeAllSessionsAsync(_uow, user, ct);
            await _uow.SaveChangesAsync(ct);
            return null;
        }, ct);

        if (error is not null)
        {
            AddError(error);
            return null;
        }

        return await ListAsync(callerId, ct);
    }
}

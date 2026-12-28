using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.OtpServices;
using MedFlow.Application.MedFlowServis.OtpServices.Concrete;
using MedFlow.Domain.Entities;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.AuthServices.Concrete;

public class AuthService : StatusGenericHandler, IAuthService
{
    private readonly IUnitOfWork _uow;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IOtpService _otpService;
    private readonly IOptions<TelegramOptions> _telegram;

    public AuthService(
        IUnitOfWork uow,
        IPasswordHasher passwordHasher,
        IJwtTokenService jwtTokenService,
        IOtpService otpService,
        IOptions<TelegramOptions> telegram)
    {
        _uow = uow;
        _passwordHasher = passwordHasher;
        _jwtTokenService = jwtTokenService;
        _otpService = otpService;
        _telegram = telegram;
    }

    public async Task<AuthResultDto?> RegisterPatientAsync(RegisterPatientRequest request, CancellationToken ct = default)
    {
        var phoneNumber = PhoneNumberNormalizer.Normalize(request.PhoneNumber);
        var phoneForms = PhoneNumberNormalizer.StorageForms(request.PhoneNumber);

        if (!PhoneNumberNormalizer.IsValidUzbek(phoneNumber))
        {
            AddError(PhoneNumberNormalizer.InvalidMessage);
            return null;
        }

        if (BirthDateRules.Validate(request.BirthDate) is { } birthError)
        {
            AddError(birthError);
            return null;
        }

        // Tasdiq raqamga emas, kodni kiritgan mijozga bog'langan: VerifyOtp bergan token talab qilinadi.
        var verificationId = await _otpService.ValidateVerificationAsync(request.VerificationToken, phoneNumber, ct);
        if (verificationId is null)
        {
            AddError("Iltimos, avval telefon raqamingizni Telegram-kod orqali tasdiqlang.");
            return null;
        }

        // Bir raqam bitta akkauntga tegishli. Lekin xodim (Admin/hamshira) o'zi ham
        // bemor bo'lishi mumkin: unda yangi akkaunt ochilmaydi, mavjud akkauntga bemor
        // kartasi ulanadi va u bir login bilan ham o'z paneliga, ham bemor sahifasiga kiradi.
        var existingUser = await _uow.Users.Query().FirstOrDefaultAsync(u => phoneForms.Contains(u.PhoneNumber), ct);
        if (existingUser is not null)
        {
            if (existingUser.Role == UserRole.Patient || existingUser.LinkedPatientId is not null)
            {
                AddError("Bu telefon raqami bilan foydalanuvchi allaqachon ro'yxatdan o'tgan.");
                return null;
            }

            // Telegram-kod raqam egasini tasdiqlaydi, parol esa akkaunt egasini:
            // boshqa odam xodim akkauntiga o'z bemor kartasini ulay olmasin.
            if (!_passwordHasher.Verify(request.Password, existingUser.PasswordHash))
            {
                AddError("Bu raqam xodim akkauntiga tegishli. Bemor kartasini shu akkauntga ulash uchun akkauntning amaldagi parolini kiriting.");
                return null;
            }
        }

        // ParentId bu yerda qabul qilinmaydi: aks holda istalgan odam o'zini begona oilaga "farzand" qilib
        // qo'sha olardi. Farzand profilini faqat xodim (Patients/Create) yoki tizimga kirgan ota-ona qo'shadi.

        // Xodim bemorni oldin kiritgan bo'lsa (shu raqam + shu ism, hali login hisobi yo'q) - yangi karta
        // ochilmaydi, o'sha kartaga ulanadi. Aks holda tarix (kurs, retsept, allergiya) ikki kartaga bo'linardi.
        // Raqam egaligi Telegram-kod bilan tasdiqlangan, shuning uchun kartani ulash xavfsiz.
        var fullName = request.FullName.Trim();
        var sameNumberCards = await _uow.Patients.Query()
            .Where(p => p.ParentId == null && p.Phone != null && phoneForms.Contains(p.Phone)
                        && !_uow.Users.Query().Any(u => u.LinkedPatientId == p.Id))
            .ToListAsync(ct);
        var existingCard = sameNumberCards.FirstOrDefault(p => string.Equals(p.FullName?.Trim(), fullName, StringComparison.OrdinalIgnoreCase));

        var patient = existingCard ?? new Patient
        {
            FullName = request.FullName,
            BirthDate = request.BirthDate,
            Phone = phoneNumber,
            ParentId = null,
            IsChild = request.IsChild,
            Allergies = request.Allergies,
            CreatedAt = DateTimeOffset.UtcNow
        };

        if (existingCard is not null && string.IsNullOrWhiteSpace(existingCard.Allergies) && !string.IsNullOrWhiteSpace(request.Allergies))
        {
            existingCard.Allergies = request.Allergies;
            _uow.Patients.Update(existingCard);
        }

        // Patient va User bitta tranzaksiyada yaratiladi: oraliqda xatolik bo'lsa
        // "orphan" Patient qolib ketmaydi.
        var user = await _uow.ExecuteInTransactionAsync<User?>(async () =>
        {
            // Tasdiq atomik sarflanadi: bitta token bilan parallel ikki so'rovdan faqat bittasi o'tadi.
            if (!await _otpService.ConsumeVerificationAsync(verificationId.Value, ct))
            {
                return null;
            }

            if (existingCard is null)
            {
                await _uow.Patients.AddAsync(patient, ct);
            }

            await _uow.SaveChangesAsync(ct);

            if (existingUser is not null)
            {
                // Rol o'zgarmaydi (Admin Admin'ligicha qoladi), faqat bemor kartasi ulanadi.
                existingUser.LinkedPatientId = patient.Id;
                _uow.Users.Update(existingUser);
                await _uow.SaveChangesAsync(ct);

                return existingUser;
            }

            var newUser = new User
            {
                Role = UserRole.Patient,
                FullName = request.FullName,
                PhoneNumber = phoneNumber,
                PasswordHash = _passwordHasher.Hash(request.Password),
                LinkedPatientId = patient.Id,
                SecurityStamp = UserPasswordReset.NewSecurityStamp(),
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _uow.Users.AddAsync(newUser, ct);
            await _uow.SaveChangesAsync(ct);

            return newUser;
        }, ct);

        if (user is null)
        {
            AddError("Tasdiqlash allaqachon ishlatilgan. Iltimos, yangi kod so'rang.");
            return null;
        }

        return await IssueTokensAsync(user, ct);
    }

    public async Task<AuthResultDto?> RegisterAdminAsync(RegisterAdminRequest request, bool callerIsAdmin, bool setupKeyValid, CancellationToken ct = default)
    {
        if (!callerIsAdmin)
        {
            // Birinchi adminni anonim yaratish faqat serverda "Auth:AdminSetupKey" sozlangan va to'g'ri
            // kiritilgan bo'lsa mumkin. Aks holda yangi serverga deploy paytida har kim admin bo'lib olardi.
            var anyAdminExists = await _uow.Users.Query().AnyAsync(u => u.Role == UserRole.Admin, ct);
            if (anyAdminExists || !setupKeyValid)
            {
                AddError("Admin akkount yaratish uchun mavjud Admin sifatida tizimga kirgan bo'lishingiz shart.");
                return null;
            }
        }

        var phoneNumber = PhoneNumberNormalizer.Normalize(request.PhoneNumber);
        var phoneForms = PhoneNumberNormalizer.StorageForms(request.PhoneNumber);

        if (!PhoneNumberNormalizer.IsValidUzbek(phoneNumber))
        {
            AddError(PhoneNumberNormalizer.InvalidMessage);
            return null;
        }

        if (await _uow.Users.Query().AnyAsync(u => phoneForms.Contains(u.PhoneNumber), ct))
        {
            AddError("Bu telefon raqami bilan foydalanuvchi allaqachon ro'yxatdan o'tgan.");
            return null;
        }

        var user = new User
        {
            Role = UserRole.Admin,
            FullName = request.FullName,
            PhoneNumber = phoneNumber,
            PasswordHash = _passwordHasher.Hash(request.Password),
            SecurityStamp = UserPasswordReset.NewSecurityStamp(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        await _uow.Users.AddAsync(user, ct);
        await _uow.SaveChangesAsync(ct);

        return await IssueTokensAsync(user, ct);
    }

    private static string? _dummyHash;

    /// <summary>Mavjud bo'lmagan foydalanuvchi uchun solishtiriladigan soxta BCrypt xeshi (bir marta hisoblanadi).</summary>
    private string DummyHash() => _dummyHash ??= _passwordHasher.Hash(Guid.NewGuid().ToString("N"));

    public async Task<AuthResultDto?> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        // Eski ("+"siz) va yangi ("+998...") yozuvlar bilan mos kelishi uchun
        // ikkala ko'rinish bo'yicha qidiramiz.
        var phoneForms = PhoneNumberNormalizer.StorageForms(request.PhoneNumber);
        var user = await _uow.Users.Query().FirstOrDefaultAsync(u => phoneForms.Contains(u.PhoneNumber), ct);
        if (user is null)
        {
            // Javob vaqti foydalanuvchi bor-yo'qligini oshkor qilmasin: BCrypt tekshiruvi baribir bajariladi.
            _passwordHasher.Verify(request.Password ?? string.Empty, DummyHash());
            AddError("Login yoki parol xato.");
            return null;
        }

        var passwordOk = _passwordHasher.Verify(request.Password ?? string.Empty, user.PasswordHash);

        if (user.LockedUntil is { } lockedUntil && lockedUntil > DateTimeOffset.UtcNow)
        {
            // Blok haqida faqat parolni to'g'ri kiritgan (haqiqiy egasi) biladi. Parolni bilmagan odamga
            // umumiy xato - shu bilan raqam ro'yxatdan o'tganini bilib bo'lmaydi.
            if (!passwordOk)
            {
                AddError("Login yoki parol xato.");
                return null;
            }

            // Soat emas, qolgan daqiqa ko'rsatiladi: LockedUntil UTC'da saqlanadi va
            // foydalanuvchiga mahalliy vaqtdan 5 soat farqli soat chiqib qolardi.
            var minutesLeft = (int)Math.Ceiling((lockedUntil - DateTimeOffset.UtcNow).TotalMinutes);
            AddError($"Hisob vaqtincha bloklangan. {minutesLeft} daqiqadan keyin qayta urinib ko'ring.");
            return null;
        }

        if (!passwordOk)
        {
            // Hisoblagich bazaning o'zida oshiriladi (UPDATE ... SET n = n + 1): parallel urinishlar
            // bir-birining natijasini yozib yubormaydi va har bir xato urinish sanaladi.
            var userId = user.Id;
            await _uow.Users.Query()
                .Where(u => u.Id == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.FailedLoginCount, u => u.FailedLoginCount + 1), ct);
            await _uow.Users.Query()
                .Where(u => u.Id == userId && u.FailedLoginCount >= AuthConstants.MaxFailedLoginAttempts)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(u => u.LockedUntil, DateTimeOffset.UtcNow.AddMinutes(AuthConstants.LockoutMinutes))
                    .SetProperty(u => u.FailedLoginCount, 0), ct);

            AddError("Login yoki parol xato.");
            return null;
        }

        if (!await IsAccountActiveAsync(user, ct))
        {
            AddError("Hisob faolsizlantirilgan. Administratorga murojaat qiling.");
            return null;
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.LastLoginAt = DateTimeOffset.UtcNow;
        user.SecurityStamp ??= UserPasswordReset.NewSecurityStamp();
        _uow.Users.Update(user);
        await _uow.SaveChangesAsync(ct);

        return await IssueTokensAsync(user, ct);
    }

    /// <summary>
    /// Telegram Mini App ichidan parolsiz kirish. initData imzosi bot tokeni bilan tekshiriladi, Telegram
    /// foydalanuvchisi botda ulashgan raqam (TELEGRAM_LINKS) orqali MedFlow hisobi topiladi. Bu parolni OTP bilan
    /// tiklash bilan bir xil darajada: ikkalasi ham shu Telegram akkauntiga egalik qilishga tayanadi.
    /// </summary>
    public const string TelegramNurseOnlyMessage = "MedFlow Mini App faqat hamshiralar uchun. Bu raqam hamshira hisobiga tegishli emas.";

    private static bool IsNurseRole(UserRole role) => role is UserRole.AdultNurse or UserRole.PediatricNurse;

    public async Task<AuthResultDto?> TelegramLoginAsync(TelegramLoginRequest request, CancellationToken ct = default)
    {
        var telegramUserId = TelegramInitData.Validate(request.InitData, _telegram.Value.BotToken, DateTimeOffset.UtcNow);
        if (telegramUserId is null)
        {
            AddError("Telegram ma'lumoti tasdiqlanmadi. Ilovani bot orqali qaytadan oching.");
            return null;
        }

        // Shaxsiy chatda chat id = foydalanuvchi id: bog'lanish botdagi /start orqali yozilgan.
        var link = await _uow.TelegramLinks.Query().AsNoTracking().FirstOrDefaultAsync(l => l.ChatId == telegramUserId, ct);
        if (link is null)
        {
            AddError("Telegram raqamingiz hali ulanmagan. Botda /start bosib, raqamingizni ulashing.");
            return null;
        }

        var phoneForms = PhoneNumberNormalizer.StorageForms(link.PhoneNumber);
        var user = await _uow.Users.Query().FirstOrDefaultAsync(u => phoneForms.Contains(u.PhoneNumber), ct);
        // Mini App faqat hamshiralar uchun: bemor, admin va boshqalar sayt orqali parol bilan kiradi.
        if (user is null || !IsNurseRole(user.Role))
        {
            AddError(TelegramNurseOnlyMessage);
            return null;
        }

        if (user.LockedUntil is { } lockedUntil && lockedUntil > DateTimeOffset.UtcNow)
        {
            var minutesLeft = (int)Math.Ceiling((lockedUntil - DateTimeOffset.UtcNow).TotalMinutes);
            AddError($"Hisob vaqtincha bloklangan. {minutesLeft} daqiqadan keyin qayta urinib ko'ring.");
            return null;
        }

        if (!await IsAccountActiveAsync(user, ct))
        {
            AddError("Hisob faolsizlantirilgan. Administratorga murojaat qiling.");
            return null;
        }

        user.LastLoginAt = DateTimeOffset.UtcNow;
        user.SecurityStamp ??= UserPasswordReset.NewSecurityStamp();
        _uow.Users.Update(user);
        await _uow.SaveChangesAsync(ct);

        return await IssueTokensAsync(user, ct);
    }

    public async Task<AuthResultDto?> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var tokenHash = _jwtTokenService.HashToken(request.RefreshToken);

        var existing = await _uow.RefreshTokens.Query()
            .FirstOrDefaultAsync(r => r.TokenHash == tokenHash, ct);

        if (existing is null || existing.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            AddError("Refresh token yaroqsiz yoki muddati o'tgan.");
            return null;
        }

        if (existing.RevokedAt is not null)
        {
            // Allaqachon almashtirilgan token qayta kelgan: u o'g'irlangan bo'lishi mumkin. Xavfsizlik uchun
            // foydalanuvchining barcha sessiyalari yopiladi (refresh token reuse detection).
            // Bir necha brauzer oynasi bir vaqtda yangilaganda eski token bir lahza kechikib kelishi tabiiy -
            // shuning uchun yaqinda (30 soniya ichida) almashtirilgan token uchun sessiyalar yopilmaydi.
            var owner = existing.RevokedAt < DateTimeOffset.UtcNow.AddSeconds(-30)
                ? await _uow.Users.GetByIdAsync(existing.UserId, ct)
                : null;
            if (owner is not null)
            {
                await UserPasswordReset.RevokeAllSessionsAsync(_uow, owner, ct);
                await _uow.SaveChangesAsync(ct);
            }

            AddError("Refresh token yaroqsiz yoki muddati o'tgan.");
            return null;
        }

        // Atomik almashtirish: bitta token bilan parallel ikki refresh'dan faqat bittasi o'tadi.
        var revokedAt = DateTimeOffset.UtcNow;
        var rotated = await _uow.RefreshTokens.Query()
            .Where(r => r.Id == existing.Id && r.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.RevokedAt, (DateTimeOffset?)revokedAt), ct);
        if (rotated == 0)
        {
            AddError("Refresh token yaroqsiz yoki muddati o'tgan.");
            return null;
        }

        var user = await _uow.Users.GetByIdAsync(existing.UserId, ct);
        if (user is null)
        {
            AddError($"{nameof(User)} (Id={existing.UserId}) topilmadi.");
            return null;
        }

        await _uow.SaveChangesAsync(ct);

        if (!await IsAccountActiveAsync(user, ct))
        {
            AddError("Hisob faolsizlantirilgan. Administratorga murojaat qiling.");
            return null;
        }

        return await IssueTokensAsync(user, ct);
    }

    public async Task<OtpResultDto?> SendOtpAsync(SendOtpRequest request, CancellationToken ct = default)
    {
        var ok = await _otpService.SendOtpAsync(request, ct);
        if (!ok)
        {
            CopyErrorsFrom(_otpService);
            return null;
        }

        return new OtpResultDto { Success = true };
    }

    public async Task<OtpResultDto?> VerifyOtpAsync(VerifyOtpRequest request, CancellationToken ct = default)
    {
        var token = await _otpService.VerifyOtpAsync(request, ct);
        if (token is null)
        {
            CopyErrorsFrom(_otpService);
            return null;
        }

        return new OtpResultDto { Success = true, VerificationToken = token };
    }

    public async Task<AuthResultDto?> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default)
    {
        var phoneNumber = PhoneNumberNormalizer.Normalize(request.PhoneNumber);
        var phoneForms = PhoneNumberNormalizer.StorageForms(request.PhoneNumber);

        // Faqat kodni o'zi tasdiqlagan mijoz (VerifyOtp bergan token egasi) parolni tiklay oladi.
        var verificationId = await _otpService.ValidateVerificationAsync(request.VerificationToken, phoneNumber, ct);
        if (verificationId is null)
        {
            AddError("Iltimos, avval telefon raqamingizni Telegram-kod orqali tasdiqlang.");
            return null;
        }

        var user = await _uow.Users.Query().FirstOrDefaultAsync(u => phoneForms.Contains(u.PhoneNumber), ct);
        if (user is null)
        {
            AddError("Bu telefon raqami bilan foydalanuvchi topilmadi.");
            return null;
        }

        var done = await _uow.ExecuteInTransactionAsync(async () =>
        {
            if (!await _otpService.ConsumeVerificationAsync(verificationId.Value, ct))
            {
                return false;
            }

            // Parol almashadi, eski sessiyalar (refresh va access tokenlar) yopiladi, blok olinadi.
            await UserPasswordReset.ApplyAsync(_uow, _passwordHasher, user, request.NewPassword, ct);
            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (!done)
        {
            AddError("Tasdiqlash allaqachon ishlatilgan. Iltimos, yangi kod so'rang.");
            return null;
        }

        return await IssueTokensAsync(user, ct);
    }

    public async Task<bool> LogoutAsync(string? refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return true;
        }

        var tokenHash = _jwtTokenService.HashToken(refreshToken);
        await _uow.RefreshTokens.Query()
            .Where(r => r.TokenHash == tokenHash && r.RevokedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.RevokedAt, (DateTimeOffset?)DateTimeOffset.UtcNow), ct);
        return true;
    }

    /// <summary>Ishdan bo'shatilgan (faolsizlantirilgan) hamshira tizimga kira olmaydi.</summary>
    private async Task<bool> IsAccountActiveAsync(User user, CancellationToken ct)
    {
        if (user.Role == UserRole.RemovedAdmin)
        {
            return false;
        }

        if (user.LinkedNurseId is not { } nurseId)
        {
            return true;
        }

        var nurse = await _uow.Nurses.GetByIdAsync(nurseId, ct);
        return nurse is null || nurse.IsActive;
    }

    private void CopyErrorsFrom(IStatusGeneric status)
    {
        foreach (var error in status.Errors)
        {
            AddError(error.ErrorResult.ErrorMessage ?? "Xatolik yuz berdi.");
        }
    }

    private async Task<AuthResultDto> IssueTokensAsync(User user, CancellationToken ct)
    {
        var (accessToken, expiresAt) = _jwtTokenService.CreateAccessToken(user);
        var (rawRefreshToken, refreshTokenHash, refreshExpiresAt) = _jwtTokenService.CreateRefreshToken();

        await _uow.RefreshTokens.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshTokenHash,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = DateTimeOffset.UtcNow
        }, ct);
        await _uow.SaveChangesAsync(ct);

        return new AuthResultDto
        {
            AccessToken = accessToken,
            RefreshToken = rawRefreshToken,
            ExpiresAt = expiresAt,
            Role = user.Role,
            Panel = ToPanel(user.Role),
            FullName = user.FullName,
            PhoneNumber = user.PhoneNumber,
            LinkedPatientId = user.LinkedPatientId,
            LinkedNurseId = user.LinkedNurseId
        };
    }

    private static string ToPanel(UserRole role) => role switch
    {
        UserRole.Patient => "Patient",
        UserRole.PediatricNurse or UserRole.AdultNurse => "Nurse",
        UserRole.Admin => "Admin",
        UserRole.Pharmacist => "Pharmacist",
        _ => "Unknown"
    };
}

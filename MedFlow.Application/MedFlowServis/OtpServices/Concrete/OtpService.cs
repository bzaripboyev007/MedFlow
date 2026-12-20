using System.Security.Cryptography;
using System.Text;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.OtpServices.Concrete;

public class OtpService : StatusGenericHandler, IOtpService
{
    private readonly IUnitOfWork _uow;
    private readonly ITelegramOtpSender _telegramSender;
    private readonly IJwtTokenService _jwtTokenService;

    public OtpService(IUnitOfWork uow, ITelegramOtpSender telegramSender, IJwtTokenService jwtTokenService)
    {
        _uow = uow;
        _telegramSender = telegramSender;
        _jwtTokenService = jwtTokenService;
    }

    public async Task<bool> SendOtpAsync(SendOtpRequest request, CancellationToken ct = default)
    {
        var phoneNumber = PhoneNumberNormalizer.Normalize(request.PhoneNumber);
        var phoneForms = PhoneNumberNormalizer.StorageForms(request.PhoneNumber);

        if (!PhoneNumberNormalizer.IsValidUzbek(phoneNumber))
        {
            AddError(PhoneNumberNormalizer.InvalidMessage);
            return false;
        }

        // TELEGRAM_LINKS.PHONE_NUMBER bot tomonidan "+998..." ko'rinishida saqlanadi,
        // shuning uchun ham "+"li, ham "+"siz saqlangan yozuvlar bo'yicha izlaymiz.
        var link = await _uow.TelegramLinks.Query().FirstOrDefaultAsync(l => phoneForms.Contains(l.PhoneNumber), ct);
        if (link is null)
        {
            AddError("Bu raqam Telegram botga ulanmagan. Avval botga '/start' bosib, telefon raqamingizni ulashing.");
            return false;
        }

        var code = GenerateCode(AuthConstants.OtpCodeLength);
        string? limitError = null;

        // Kutish (60 soniya) va kunlik limit tekshiruvi hamda yangi kodni yozish bitta raqam-qulfi ostida:
        // parallel so'rovlar ikkalasi ham tekshiruvdan o'tib, ketma-ket bir nechta kod yuborib yubormasin.
        var phoneLockId = long.Parse(new string(phoneNumber.Where(char.IsDigit).ToArray()));
        await _uow.ExecuteInTransactionAsync(async () =>
        {
            await _uow.AcquireRecordLockAsync("otp-send", phoneLockId, ct);

            var lastCode = await _uow.OtpCodes.Query()
                .Where(o => phoneForms.Contains(o.PhoneNumber))
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (lastCode is not null &&
                lastCode.CreatedAt.AddSeconds(AuthConstants.OtpResendCooldownSeconds) > DateTimeOffset.UtcNow)
            {
                var wait = (int)(lastCode.CreatedAt.AddSeconds(AuthConstants.OtpResendCooldownSeconds) - DateTimeOffset.UtcNow).TotalSeconds;
                limitError = $"Iltimos, {Math.Max(wait, 1)} soniyadan keyin qayta urinib ko'ring.";
                return false;
            }

            // Kunlik limit: kodni qayta-qayta so'rab, har biriga 5 tadan taxmin qilib ko'rishni (brute force) cheklaydi.
            var dayAgo = DateTimeOffset.UtcNow.AddDays(-1);
            var sentToday = await _uow.OtpCodes.Query()
                .CountAsync(o => phoneForms.Contains(o.PhoneNumber) && o.CreatedAt > dayAgo, ct);
            if (sentToday >= AuthConstants.OtpMaxCodesPerDay)
            {
                limitError = "Bu raqamga bugun juda ko'p kod yuborildi. Ertaga qayta urinib ko'ring.";
                return false;
            }

            var otp = new OtpCode
            {
                PhoneNumber = phoneNumber,
                // Bazada kodning o'zi emas, faqat xeshi saqlanadi.
                Code = HashCode(code),
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(AuthConstants.OtpExpiryMinutes),
                IsUsed = false,
                AttemptCount = 0,
                CreatedAt = DateTimeOffset.UtcNow
            };
            await _uow.OtpCodes.AddAsync(otp, ct);
            await _uow.SaveChangesAsync(ct);
            return true;
        }, ct);

        if (limitError is not null)
        {
            AddError(limitError);
            return false;
        }

        var sent = await _telegramSender.SendMessageAsync(
            link.ChatId,
            $"🔐 MedFlow tasdiqlash kodi: {code}\n\nKod {AuthConstants.OtpExpiryMinutes} daqiqa amal qiladi. Hech kimga aytmang.",
            ct);

        if (!sent)
        {
            AddError("Telegram orqali xabar yuborib bo'lmadi. Botni bloklamaganingizga ishonch hosil qiling.");
            return false;
        }

        return true;
    }

    public async Task<string?> VerifyOtpAsync(VerifyOtpRequest request, CancellationToken ct = default)
    {
        var phoneForms = PhoneNumberNormalizer.StorageForms(request.PhoneNumber);
        var code = (request.Code ?? string.Empty).Trim();

        var otp = await _uow.OtpCodes.Query()
            .Where(o => phoneForms.Contains(o.PhoneNumber) && !o.IsUsed && o.ExpiresAt > DateTimeOffset.UtcNow)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (otp is null)
        {
            AddError("Kod topilmadi yoki muddati o'tgan. Yangi kod so'rang.");
            return null;
        }

        // Urinish atomik tarzda hisoblanadi: parallel so'rovlar bilan 5 tadan ko'p taxmin qilib bo'lmaydi.
        var reserved = await _uow.OtpCodes.Query()
            .Where(o => o.Id == otp.Id && !o.IsUsed && o.AttemptCount < AuthConstants.OtpMaxVerifyAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.AttemptCount, o => o.AttemptCount + 1), ct);
        if (reserved == 0)
        {
            AddError("Urinishlar soni tugadi. Yangi kod so'rang.");
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(HashCode(code)), Encoding.UTF8.GetBytes(otp.Code)))
        {
            AddError("Kod noto'g'ri.");
            return null;
        }

        var verifiedAt = DateTimeOffset.UtcNow;
        var marked = await _uow.OtpCodes.Query()
            .Where(o => o.Id == otp.Id && !o.IsUsed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.IsUsed, true)
                .SetProperty(o => o.VerifiedAt, verifiedAt), ct);
        if (marked == 0)
        {
            AddError("Kod allaqachon ishlatilgan. Yangi kod so'rang.");
            return null;
        }

        // Tasdiq faqat shu tokenni olgan mijozga tegishli: ro'yxatdan o'tish va parol tiklash uni talab qiladi.
        return _jwtTokenService.CreateOtpVerificationToken(
            otp.Id,
            PhoneNumberNormalizer.Normalize(otp.PhoneNumber),
            verifiedAt.AddMinutes(AuthConstants.OtpVerificationValidMinutes));
    }

    public async Task<long?> ValidateVerificationAsync(string? verificationToken, string phoneNumber, CancellationToken ct = default)
    {
        var claims = _jwtTokenService.ValidateOtpVerificationToken(verificationToken);
        if (claims is not { } c || c.PhoneNumber != PhoneNumberNormalizer.Normalize(phoneNumber))
        {
            return null;
        }

        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-AuthConstants.OtpVerificationValidMinutes);
        var stillValid = await _uow.OtpCodes.Query()
            .AnyAsync(o => o.Id == c.OtpId && o.IsUsed && o.VerifiedAt != null && o.VerifiedAt > cutoff, ct);

        return stillValid ? c.OtpId : null;
    }

    public async Task<bool> ConsumeVerificationAsync(long otpId, CancellationToken ct = default)
    {
        // Atomik "sarflash": bir xil token bilan parallel ikki so'rovdan faqat bittasi o'tadi.
        var consumed = await _uow.OtpCodes.Query()
            .Where(o => o.Id == otpId && o.IsUsed && o.VerifiedAt != null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.VerifiedAt, (DateTimeOffset?)null), ct);

        return consumed == 1;
    }

    private static string GenerateCode(int length)
    {
        var max = (int)Math.Pow(10, length);
        var value = RandomNumberGenerator.GetInt32(0, max);
        return value.ToString(new string('0', length));
    }

    private static string HashCode(string code)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}

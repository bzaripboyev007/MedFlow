using MedFlow.Domain.Entities;

namespace MedFlow.Application.Common.Interfaces;

public interface IJwtTokenService
{
    (string AccessToken, DateTimeOffset ExpiresAt) CreateAccessToken(User user);

    /// <summary>Yangi xom refresh token va uning hash'ini yaratadi (xom qiymat mijozga qaytariladi, hash bazaga yoziladi).</summary>
    (string RawToken, string TokenHash, DateTimeOffset ExpiresAt) CreateRefreshToken();

    /// <summary>Mijoz yuborgan xom refresh tokenni bazadagi hash bilan solishtirish uchun.</summary>
    string HashToken(string rawToken);

    /// <summary>
    /// OTP muvaffaqiyatli tekshirilgach mijozga beriladigan bir martalik tasdiq tokeni (imzolangan, qisqa muddatli).
    /// Ro'yxatdan o'tish va parol tiklash shu tokenni talab qiladi: tasdiq faqat raqamga emas, kodni kiritgan mijozga bog'lanadi.
    /// </summary>
    string CreateOtpVerificationToken(long otpId, string phoneNumber, DateTimeOffset expiresAt);

    /// <summary>Tasdiq tokenini tekshiradi; yaroqli bo'lsa (OtpId, PhoneNumber), aks holda null.</summary>
    (long OtpId, string PhoneNumber)? ValidateOtpVerificationToken(string? token);
}

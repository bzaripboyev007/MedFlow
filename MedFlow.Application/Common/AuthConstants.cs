namespace MedFlow.Application.Common;

public static class AuthConstants
{
    // Hisob bo'yicha umumiy chegara (taqsimlangan brute-force'ga qarshi). Bitta IP + raqam juftligi uchun
    // qattiqroq chegara MedFlow/Auth/LoginThrottle'da: begona odam 5 ta xato bilan hisobni bloklay olmasin.
    public const int MaxFailedLoginAttempts = 25;
    public const int MinPasswordLength = 8;
    public const int LockoutMinutes = 15;

    public const int OtpCodeLength = 6;
    public const int OtpExpiryMinutes = 5;
    // Kod tasdiqlangandan keyin formani to'ldirib yuborish uchun beriladigan vaqt.
    // Kodning o'zi 5 daqiqa amal qiladi, lekin forma to'ldirish ko'proq vaqt oladi.
    public const int OtpVerificationValidMinutes = 15;
    public const int OtpMaxVerifyAttempts = 5;
    public const int OtpResendCooldownSeconds = 60;
    public const int OtpMaxCodesPerDay = 10;
}

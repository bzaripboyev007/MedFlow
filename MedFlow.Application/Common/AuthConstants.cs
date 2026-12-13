namespace MedFlow.Application.Common;

public static class AuthConstants
{
    public const int MaxFailedLoginAttempts = 5;
    public const int MinPasswordLength = 6;
    public const int LockoutMinutes = 15;

    public const int OtpCodeLength = 6;
    public const int OtpExpiryMinutes = 5;
    // Kod tasdiqlangandan keyin formani to'ldirib yuborish uchun beriladigan vaqt.
    // Kodning o'zi 5 daqiqa amal qiladi, lekin forma to'ldirish ko'proq vaqt oladi.
    public const int OtpVerificationValidMinutes = 15;
    public const int OtpMaxVerifyAttempts = 5;
    public const int OtpResendCooldownSeconds = 60;
}

using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.OtpServices.Concrete;

public interface IOtpService : IStatusGeneric
{
    /// <summary>Telegram botga ulangan raqamga bir martalik tasdiqlash kodini yuboradi.</summary>
    Task<bool> SendOtpAsync(SendOtpRequest request, CancellationToken ct = default);

    /// <summary>
    /// Kodni tekshiradi. To'g'ri bo'lsa kodni "ishlatilgan" deb belgilaydi va mijozga bir martalik
    /// tasdiq tokenini qaytaradi; xato bo'lsa null.
    /// </summary>
    Task<string?> VerifyOtpAsync(VerifyOtpRequest request, CancellationToken ct = default);

    /// <summary>
    /// Tasdiq tokeni shu raqamga tegishli, muddati o'tmagan va hali sarflanmaganini tekshiradi.
    /// Yaroqli bo'lsa OTP yozuvining Id sini qaytaradi (sarflamaydi).
    /// </summary>
    Task<long?> ValidateVerificationAsync(string? verificationToken, string phoneNumber, CancellationToken ct = default);

    /// <summary>Tasdiqni atomik "sarflaydi": bitta tasdiq faqat bitta amal uchun yaraydi. Sarflangan bo'lsa false.</summary>
    Task<bool> ConsumeVerificationAsync(long otpId, CancellationToken ct = default);
}

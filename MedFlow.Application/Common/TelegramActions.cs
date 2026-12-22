namespace MedFlow.Application.Common;

/// <summary>Telegram inline tugmalarining callback_data prefikslari ("{prefix}:{id}").</summary>
public static class TelegramActions
{
    /// <summary>Seansni ko'chirish: "rs:{sessionId}".</summary>
    public const string PostponeSession = "rs";

    /// <summary>Bronni bekor qilish - tasdiq so'raladi: "bc:{bookingId}".</summary>
    public const string CancelBooking = "bc";

    /// <summary>Bekor qilish tasdiqlandi: "bcy:{bookingId}".</summary>
    public const string CancelBookingYes = "bcy";

    /// <summary>Bekor qilishdan voz kechildi: "bcn:{bookingId}".</summary>
    public const string CancelBookingNo = "bcn";

    /// <summary>Hamshira bronni qabul qildi: "bna:{bookingId}".</summary>
    public const string NurseAcceptBooking = "bna";
}

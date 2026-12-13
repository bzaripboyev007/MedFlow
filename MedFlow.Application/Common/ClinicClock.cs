namespace MedFlow.Application.Common;

/// <summary>
/// Klinikaning mahalliy vaqti (Toshkent, UTC+5, yozgi vaqt yo'q).
/// Seans (SESSIONS.SCHEDULED_AT) va bron (BOOKING_DATE/BOOKING_TIME) vaqtlari foydalanuvchi kiritgan
/// "devor soati" ko'rinishida, nol offset bilan saqlanadi: "09:00" -> 09:00+00:00. Shu sababli ular
/// <see cref="DateTimeOffset.UtcNow"/> bilan emas, <see cref="Now"/> bilan solishtirilishi shart -
/// aks holda har bir taqqoslash 5 soatga siljiydi.
/// </summary>
public static class ClinicClock
{
    public static readonly TimeSpan UtcOffset = TimeSpan.FromHours(5);

    /// <summary>Hozirgi mahalliy vaqt, saqlangan seans vaqtlari bilan bir xil ko'rinishda (offset 0).</summary>
    public static DateTimeOffset Now => DateTimeOffset.UtcNow.Add(UtcOffset);

    /// <summary>Klinikadagi bugungi sana.</summary>
    public static DateOnly Today => DateOnly.FromDateTime(Now.DateTime);
}

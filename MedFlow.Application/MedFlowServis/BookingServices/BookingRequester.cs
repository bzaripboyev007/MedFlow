namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>
/// Bronni kim yuborayotgani. Bron endpointi ochiq (mehmon ham yubora oladi), shuning uchun
/// retsept biriktirishda kimligini bilish kerak: begona retseptni bronga ulab bo'lmasin.
/// </summary>
/// <param name="PatientId">Tizimga kirgan bemorning karta Id si; mehmon yoki xodim bo'lsa null.</param>
/// <param name="IsStaff">Admin yoki hamshira.</param>
public record BookingRequester(long? PatientId, bool IsStaff)
{
    public static BookingRequester Guest { get; } = new(null, false);
}

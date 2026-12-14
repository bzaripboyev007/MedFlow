namespace MedFlow.Application.MedFlowServis.SessionServices;

/// <summary>
/// Hamshiraning bir kunlik tashrifi - kurs seansi yoki onlayn bron. Vaqt bo'yicha tartiblangan
/// ro'yxat + xarita havolasi: GPS'siz "marshrut".
/// </summary>
public class NurseDayItemDto
{
    /// <summary>"session" (kurs seansi) yoki "booking" (onlayn bron).</summary>
    public string Kind { get; set; } = null!;

    /// <summary>Seans Id yoki bron Id (Kind ga qarab).</summary>
    public long Id { get; set; }
    public long? CourseId { get; set; }

    /// <summary>"HH:mm".</summary>
    public string Time { get; set; } = null!;

    /// <summary>Seans uchun "3/10" ko'rinishida; bron uchun null.</summary>
    public string? Progress { get; set; }

    /// <summary>Seans: Pending/Arrived/...; bron: holat nomi ("Yangi", "Kelgan", ...).</summary>
    public string Status { get; set; } = null!;
    public string PatientName { get; set; } = null!;
    public string? PatientPhone { get; set; }
    public string? Allergies { get; set; }
    public bool IsHome { get; set; }
    public string? Address { get; set; }
    public string? Landmark { get; set; }

    /// <summary>Yandex Maps qidiruv havolasi - hamshira bir bosishda yo'lni ochadi.</summary>
    public string? MapUrl { get; set; }
}

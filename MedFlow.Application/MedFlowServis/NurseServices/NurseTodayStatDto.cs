namespace MedFlow.Application.MedFlowServis.NurseServices;

/// <summary>
/// Admin "Hamshira Panel"i uchun: hamshiraning bir kunlik ishi (bronlar + kurs seanslari).
/// Vaqtlar klinika devor soatida ("HH:mm").
/// </summary>
public class NurseTodayStatDto
{
    public int NurseId { get; set; }
    public string FullName { get; set; } = null!;
    public string Type { get; set; } = null!;
    public decimal Rating { get; set; }

    /// <summary>Shu kunga rejalashtirilgan jami tashrif (bekor qilinganlarsiz).</summary>
    public int Planned { get; set; }

    /// <summary>Qabul qilingan bemorlar (kelgan, jarayonda yoki yakunlangan).</summary>
    public int Received { get; set; }

    /// <summary>Yakunlangan tashriflar.</summary>
    public int Finished { get; set; }

    /// <summary>Hali kelmagan (kutilayotgan) tashriflar.</summary>
    public int Waiting { get; set; }

    /// <summary>Muolajalarga ketgan jami vaqt (daqiqa). Boshlanish yoki tugash vaqti yozilmagan tashriflar kirmaydi.</summary>
    public int WorkedMinutes { get; set; }

    /// <summary>Birinchi bemor qabul qilingan vaqt.</summary>
    public string? FirstStart { get; set; }

    /// <summary>Oxirgi muolaja tugagan vaqt.</summary>
    public string? LastEnd { get; set; }

    /// <summary>Hozir muolaja ustida (jarayondagi bron yoki boshlangan seans bor).</summary>
    public bool BusyNow { get; set; }

    /// <summary>Hozir ilovada (oxirgi 2 daqiqada so'rov yuborgan).</summary>
    public bool IsOnline { get; set; }

    /// <summary>"Male", "Female" yoki null (ko'rsatilmagan).</summary>
    public string? Gender { get; set; }
}

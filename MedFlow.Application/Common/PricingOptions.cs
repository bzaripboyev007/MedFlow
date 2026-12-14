namespace MedFlow.Application.Common;

/// <summary>
/// Narxlar uchun yagona manba - appsettings.json dagi "Pricing" bo'limi.
/// Bron ham, kurs to'lovi ham, frontend ham (GET /ServiceTypes/Pricing) shu qiymatlarni ishlatadi.
/// </summary>
public class PricingOptions
{
    public const string SectionName = "Pricing";

    /// <summary>Uyga chaqiruv uchun yo'l haqi (bron ham, kurs ham shu qiymatni ishlatadi).</summary>
    public decimal HomeVisitFee { get; set; } = 25000m;

    /// <summary>Hamshiraga narx ko'rsatilmaganda standart tashrif narxi.</summary>
    public decimal DefaultNurseVisitPrice { get; set; } = 50000m;
}

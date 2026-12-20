namespace MedFlow.Application.Common;

public static class BookingConstants
{
    /// <summary>Bitta telefon raqamiga bir vaqtda ochiq (Yangi / Qabul qilingan, bugun va keyin) bronlar chegarasi.</summary>
    public const int MaxOpenBookingsPerPhone = 3;

    // Narxlar (yo'l haqi, standart tashrif narxi) endi PricingOptions'da - appsettings.json "Pricing".

    public const string PatientTypeAdult = "adult";
    public const string PatientTypeChild = "child";

    public const string ServiceTypeHome = "home";
    public const string ServiceTypeClinic = "clinic";

    // Bron holatlari endi ID bilan boshqariladi - StatusIdConst'ga qarang.
}

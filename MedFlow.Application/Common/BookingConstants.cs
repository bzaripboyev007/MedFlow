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

    /// <summary>
    /// Hamshira bronni shu muddat ichida "Qabul qildim" bilan tasdiqlashi kerak. Aks holda bron shu vaqtga
    /// mos va bo'sh boshqa hamshiraga avtomatik o'tadi.
    /// </summary>
    public const int NurseConfirmTimeoutMinutes = 10;

    /// <summary>Oila a'zosi akkaunt egasiga kim: farzandi yoki yaqini.</summary>
    public const string RelationChild = "child";
    public const string RelationRelative = "relative";

    /// <summary>Bitta akkauntga qo'shiladigan oila a'zolari chegarasi (o'zidan tashqari).</summary>
    public const int MaxFamilyMembers = 10;

    // Bron holatlari endi ID bilan boshqariladi - StatusIdConst'ga qarang.
}

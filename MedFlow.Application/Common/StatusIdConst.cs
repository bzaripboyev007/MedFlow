namespace MedFlow.Application.Common;

/// <summary>
/// Statuslar spravochnigi (ADM.ENUM_STATUS) ID'lari - kodda shartlar uchun.
/// Nomlar (ru/uz/en) bazadagi spravochnikda turadi, bu yerda faqat ID'lar.
/// Yangi status qo'shilsa: shu yerga konstanta + EnumStatusConfiguration.HasData + migratsiya.
/// </summary>
public static class StatusIdConst
{
    /// <summary>Создан - bron yaratildi, hamshira hali qabul qilmagan ("Yangi").</summary>
    public const int CREATED = 1;

    /// <summary>
    /// CREATED bronni hamshira "Qabul qildim" bilan tasdiqlagach (Booking.NurseConfirmedAt) ko'rinadigan holat nomi.
    /// Alohida ID emas: bemor hali kelmagan, ko'chirish/bekor qilish/eslatma qoidalari "Yangi" bilan bir xil.
    /// </summary>
    public const string NurseConfirmedName = "Qabul qilindi";

    /// <summary>Проведено - bemor keldi / hamshira qabul qildi ("Kelgan").</summary>
    public const int ACCEPTED = 2;

    /// <summary>
    /// Удален - eski usulda o'chirilgan bronlar uchun. Endi o'chirish Booking.IsDeleted bilan
    /// qilinadi va asl holat saqlanadi, shuning uchun yangi bronlarga bu ID qo'yilmaydi.
    /// </summary>
    public const int DELETED = 5;

    /// <summary>Выполняется - muolaja jarayonda ("Jarayonda").</summary>
    public const int EXECUTING = 6;

    /// <summary>Отменено - bron bekor qilindi ("Bekor qilindi").</summary>
    public const int CANCELED = 21;

    /// <summary>Законченный - muolaja yakunlandi ("Yakunlandi").</summary>
    public const int FINISHED = 22;

    /// <summary>Hamshira UpdateStatus orqali o'rnata oladigan holatlar (DELETED yo'q - faqat Admin o'chiradi).</summary>
    public static readonly int[] AllowedBookingStatuses = { CREATED, ACCEPTED, EXECUTING, FINISHED, CANCELED };

    /// <summary>Hamshira vaqtini band qiladigan (hal qilinmagan) holatlar.</summary>
    public static readonly int[] ActiveBookingStatuses = { CREATED, ACCEPTED, EXECUTING };

    /// <summary>Bemor haqiqatan kelgan (tashrif hisoblanadigan) holatlar.</summary>
    public static readonly int[] VisitedBookingStatuses = { ACCEPTED, EXECUTING, FINISHED };

    /// <summary>
    /// Hamshira uchun ruxsat etilgan bron holati o'tishlari (Yangi -> Kelgan -> Jarayonda -> Yakunlandi,
    /// istalgan ochiq holatdan Bekor qilindi). Yakunlangan/bekor qilingan bron qayta ochilmaydi (faqat Admin).
    /// EXECUTING -> ACCEPTED: eski versiyada yangi bronlar darhol EXECUTING bo'lib yozilgan edi.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, int[]> BookingTransitions = new Dictionary<int, int[]>
    {
        [CREATED] = new[] { ACCEPTED, CANCELED },
        [ACCEPTED] = new[] { EXECUTING, FINISHED, CANCELED },
        [EXECUTING] = new[] { ACCEPTED, FINISHED, CANCELED },
        [FINISHED] = Array.Empty<int>(),
        [CANCELED] = Array.Empty<int>()
    };
}

namespace MedFlow.Domain.Enums;

public enum NurseType
{
    Pediatric = 1,
    Adult = 2
}

public enum Gender
{
    Male = 1,
    Female = 2
}

public enum LocationType
{
    Clinic = 1,
    Home = 2
}

public enum CourseStatus
{
    Pending = 1,
    Active = 2,
    Paused = 3,
    Done = 4,
    Cancelled = 5
}

public enum SessionStatus
{
    Pending = 1,
    /// <summary>"Keldim" bosildi = muolaja boshlandi. Alohida "boshladim" bosqichi yo'q.</summary>
    Arrived = 2,

    /// <summary>
    /// Ishlatilmaydi: hech bir endpoint bu holatni qo'ymaydi ("Keldim" = boshlandi, ya'ni Arrived).
    /// Bazadagi qiymat (3) bilan moslik uchun qoldirilgan - yangi kodda o'rnatmang.
    /// </summary>
    InProgress = 3,
    Done = 4,
    Missed = 5,
    Rescheduled = 6,

    /// <summary>Kurs bekor qilingan/qo'lda yakunlangani sababli o'tkazilmaydigan seans.</summary>
    Cancelled = 7
}

public enum WalletSource
{
    Pharmacy = 1,
    External = 2
}

/// <summary>Kurs tugagach shkafda qolgan (dorixonadan olingan) dori bilan nima qilinadi.</summary>
public enum WalletLeftoverAction
{
    /// <summary>Ochilmagan - omborga qaytadi, pul olinmaydi.</summary>
    ReturnToStock = 1,
    /// <summary>Bemor olib ketadi - narxi kurs to'loviga qo'shiladi.</summary>
    GiveToPatient = 2
}

public enum IssueSource
{
    PatientWallet = 1,
    Pharmacy = 2
}

public enum AssignmentMode
{
    Auto = 1,
    Manual = 2
}

public enum PaymentMethod
{
    Cash = 1,
    Card = 2,
    Click = 3,
    Payme = 4,
    /// <summary>Hisob raqamga o'tkazma (h/r).</summary>
    BankTransfer = 5
}

/// <summary>Baho qayerdan kelgan.</summary>
public enum FeedbackSource
{
    Web = 1,
    Telegram = 2
}

public enum UserRole
{
    Patient = 1,
    PediatricNurse = 2,
    AdultNurse = 3,
    Admin = 4,

    /// <summary>Dorixonachi/kassir: dori narxi, omborga kirim, to'lov qabul qilish.</summary>
    Pharmacist = 5,

    /// <summary>
    /// O'chirilgan admin. Yozuv bazada qoladi (audit logda kim ekani ko'rinsin), lekin hech qanday ruxsati yo'q
    /// va tizimga kira olmaydi.
    /// </summary>
    RemovedAdmin = 6
}

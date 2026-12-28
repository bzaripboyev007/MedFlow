using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.BookingServices;

public class BookingDto : BaseListDto<long>, ILinkToEntity<Booking>, IHaveStatusId, IHaveBookingMedicines, IHaveBookingPayments, MedFlow.Application.MedFlowServis.FeedbackServices.IHaveBookingFeedback
{
    // Id - BaseListDto'da.
    public string FullName { get; set; } = null!;
    public string Phone { get; set; } = null!;
    public string PatientType { get; set; } = null!;
    public string ServiceType { get; set; } = null!;
    public string? Address { get; set; }
    public string? Landmark { get; set; }
    public int NurseId { get; set; }
    /// <summary>Kursga aylantirilgan bo'lsa - kurs ID'si.</summary>
    public long? ConvertedCourseId { get; set; }

    /// <summary>Hamshira biriktirilgan vaqt (UTC). Shundan 10 daqiqa ichida "Qabul qildim" bosilishi kerak.</summary>
    public DateTimeOffset? NurseAssignedAt { get; set; }

    /// <summary>Hamshira "Qabul qildim" bosgan vaqt (UTC). Null - hali tasdiqlamagan.</summary>
    public DateTimeOffset? NurseConfirmedAt { get; set; }

    /// <summary>Admin boshqa hamshiraga o'tkazgandagi sabab.</summary>
    public string? ReassignReason { get; set; }

    /// <summary>Chek Telegram orqali yetkazildimi (bemor / hamshira / admin). Null - hali yuborilmagan.</summary>
    public bool? ReceiptSentToPatient { get; set; }
    public bool? ReceiptSentToNurse { get; set; }
    public bool? ReceiptSentToAdmin { get; set; }

    /// <summary>Akkauntdagi qaysi bemor kartasi uchun (oila a'zosi). Eski bronlarda null.</summary>
    public long? PatientId { get; set; }
    public string NurseName { get; set; } = null!;
    public string BookingDate { get; set; } = null!;
    public string BookingTime { get; set; } = null!;
    /// <summary>Retsept biriktirilganmi. Faylning o'zi: GET /Bookings/Prescription/{id} (egalik tekshiruvi bilan).</summary>
    public bool HasPrescription { get; set; }

    /// <summary>Bemor kartasidagi allergiya (bron telefoni + ismi bo'yicha topiladi). Yo'q bo'lsa null.</summary>
    [IgnoreMap]
    public string? PatientAllergies { get; set; }
    public int StatusId { get; set; }

    /// <summary>Holat nomi ADM.ENUM_STATUS spravochnigidan (NAME_UZ): "Yangi", "Jarayonda", ...</summary>
    public string Status { get; set; } = null!;
    public decimal TotalPrice { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Admin jurnaldan o'chirgan (faqat admin hisobotidagi ro'yxatda true bo'lishi mumkin).</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Qabul paytida berilgan dorilar (servisda alohida so'rov bilan to'ldiriladi).</summary>
    [IgnoreMap]
    public List<BookingMedicineDto> Medicines { get; set; } = new();

    /// <summary>Dorilar jami narxi.</summary>
    [IgnoreMap]
    public decimal MedicinesTotal { get; set; }

    /// <summary>Bemor to'laydigan jami: xizmat (TotalPrice) + dorilar.</summary>
    public decimal GrandTotal => TotalPrice + MedicinesTotal;

    /// <summary>Bron bo'yicha kelgan pullar (avans, qisman, qoldiq).</summary>
    [IgnoreMap]
    public List<BookingPaymentDto> Payments { get; set; } = new();

    [IgnoreMap]
    public decimal PaidTotal { get; set; }

    /// <summary>Qolgan qarz: jami - to'langan (0 dan kam emas).</summary>
    public decimal Debt => Math.Max(0m, GrandTotal - PaidTotal);

    /// <summary>Bemor bahosi (1..5), baholanmagan bo'lsa null.</summary>
    [IgnoreMap]
    public int? FeedbackScore { get; set; }

    [IgnoreMap]
    public string? FeedbackComment { get; set; }
}

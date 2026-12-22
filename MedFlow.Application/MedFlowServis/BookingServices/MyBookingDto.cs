using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>
/// Bemorning o'z bronlari ro'yxati uchun yengil ko'rinish (GET /Bookings/GetListBron).
/// Retsept rasmi (Base64) va manzil kabi og'ir/maxfiy maydonlar ataylab yo'q.
/// Maydonlar <see cref="Booking"/> modelidan olinadi (ILinkToEntity): nomi bir xillari avtomatik,
/// farqlilari <see cref="GetListBronDtoConfig"/> da.
/// </summary>
public class GetListBronDto : BaseListDto<long>, ILinkToEntity<Booking>, IHaveStatusId, IHaveBookingMedicines, IHaveBookingPayments, MedFlow.Application.MedFlowServis.FeedbackServices.IHaveBookingFeedback
{
    // Id - BaseListDto'da.
    public string FullName { get; set; } = null!;

    /// <summary>Bron telefoni (qarzdorlar ro'yxatida qo'ng'iroq qilish uchun; bemorga - o'z raqami).</summary>
    public string Phone { get; set; } = null!;
    public string BookingDate { get; set; } = null!;
    public string BookingTime { get; set; } = null!;
    public int NurseId { get; set; }
    public long? ConvertedCourseId { get; set; }

    /// <summary>Hamshira biriktirilgan vaqt (UTC). Shundan 10 daqiqa ichida "Qabul qildim" bosilishi kerak.</summary>
    public DateTimeOffset? NurseAssignedAt { get; set; }

    /// <summary>Hamshira "Qabul qildim" bosgan vaqt (UTC). Null - hali tasdiqlamagan.</summary>
    public DateTimeOffset? NurseConfirmedAt { get; set; }

    /// <summary>Admin boshqa hamshiraga o'tkazgandagi sabab.</summary>
    public string? ReassignReason { get; set; }

    /// <summary>Akkauntdagi qaysi bemor kartasi uchun (oila a'zosi). Eski bronlarda null.</summary>
    public long? PatientId { get; set; }
    public string NurseName { get; set; } = null!;
    public decimal TotalPrice { get; set; }
    /// <summary>"home" yoki "clinic".</summary>
    public string ServiceType { get; set; } = null!;

    /// <summary>"adult" yoki "child" - admin bronni boshqa hamshiraga o'tkazganda mos turdagi hamshira tanlanadi.</summary>
    public string PatientType { get; set; } = null!;
    public int StatusId { get; set; }

    /// <summary>Holat nomi ADM.ENUM_STATUS spravochnigidan (NAME_UZ): "Yangi", "Jarayonda", ...</summary>
    public string Status { get; set; } = null!;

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

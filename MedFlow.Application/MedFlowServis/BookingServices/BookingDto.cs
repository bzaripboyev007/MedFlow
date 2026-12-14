using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.BookingServices;

public class BookingDto : BaseListDto<long>, ILinkToEntity<Booking>, IHaveStatusId, IHaveBookingMedicines
{
    // Id - BaseListDto'da.
    public string FullName { get; set; } = null!;
    public string Phone { get; set; } = null!;
    public string PatientType { get; set; } = null!;
    public string ServiceType { get; set; } = null!;
    public string? Address { get; set; }
    public string? Landmark { get; set; }
    public int NurseId { get; set; }
    public string NurseName { get; set; } = null!;
    public string BookingDate { get; set; } = null!;
    public string BookingTime { get; set; } = null!;
    /// <summary>Retsept biriktirilganmi. Faylning o'zi: GET /Bookings/Prescription/{id} (egalik tekshiruvi bilan).</summary>
    public bool HasPrescription { get; set; }
    public int StatusId { get; set; }

    /// <summary>Holat nomi ADM.ENUM_STATUS spravochnigidan (NAME_UZ): "Yangi", "Jarayonda", ...</summary>
    public string Status { get; set; } = null!;
    public decimal TotalPrice { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Qabul paytida berilgan dorilar (servisda alohida so'rov bilan to'ldiriladi).</summary>
    [IgnoreMap]
    public List<BookingMedicineDto> Medicines { get; set; } = new();

    /// <summary>Dorilar jami narxi.</summary>
    [IgnoreMap]
    public decimal MedicinesTotal { get; set; }

    /// <summary>Bemor to'laydigan jami: xizmat (TotalPrice) + dorilar.</summary>
    public decimal GrandTotal => TotalPrice + MedicinesTotal;
}

using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>
/// Bron to'liq ko'rinishi. Maydonlar <see cref="Booking"/> modelidan olinadi (ILinkToEntity):
/// nomi bir xillari avtomatik, farqlilari <see cref="BookingDtoConfig"/> da.
/// </summary>
public class BookingDto : BaseListDto<long>, ILinkToEntity<Booking>, IHaveStatusId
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
    public string? PrescriptionFile { get; set; }
    public string? PrescriptionUrl { get; set; }
    public int StatusId { get; set; }

    /// <summary>Holat nomi ADM.ENUM_STATUS spravochnigidan (NAME_UZ): "Yangi", "Jarayonda", ...</summary>
    public string Status { get; set; } = null!;
    public decimal TotalPrice { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

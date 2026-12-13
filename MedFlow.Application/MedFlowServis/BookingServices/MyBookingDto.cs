using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>
/// Bemorning o'z bronlari ro'yxati uchun yengil ko'rinish (GET /Bookings/GetListBron).
/// Retsept rasmi (Base64) va manzil kabi og'ir/maxfiy maydonlar ataylab yo'q.
/// Maydonlar <see cref="Booking"/> modelidan olinadi (ILinkToEntity): nomi bir xillari avtomatik,
/// farqlilari <see cref="GetListBronDtoConfig"/> da.
/// </summary>
public class GetListBronDto : BaseListDto<long>, ILinkToEntity<Booking>, IHaveStatusId
{
    // Id - BaseListDto'da.
    public string FullName { get; set; } = null!;
    public string BookingDate { get; set; } = null!;
    public string BookingTime { get; set; } = null!;
    public string NurseName { get; set; } = null!;
    public decimal TotalPrice { get; set; }
    /// <summary>"home" yoki "clinic".</summary>
    public string ServiceType { get; set; } = null!;
    public int StatusId { get; set; }

    /// <summary>Holat nomi ADM.ENUM_STATUS spravochnigidan (NAME_UZ): "Yangi", "Jarayonda", ...</summary>
    public string Status { get; set; } = null!;
}

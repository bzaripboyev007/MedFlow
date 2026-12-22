#nullable enable
namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>Admin bronni boshqa hamshiraga o'tkazadi: kimga va nima uchun (audit logga yoziladi).</summary>
public class ReassignBookingRequest
{
    public int NurseId { get; set; }
    public string? Reason { get; set; }
}

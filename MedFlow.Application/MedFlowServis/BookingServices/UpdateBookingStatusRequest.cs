namespace MedFlow.Application.MedFlowServis.BookingServices;

public class UpdateBookingStatusRequest
{
    /// <summary>Holat ID'si - ADM.ENUM_STATUS.ID (StatusIdConst): 1, 2, 6, 21, 22.</summary>
    public int? StatusId { get; set; }
}

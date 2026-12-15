namespace MedFlow.Application.MedFlowServis.BookingServices;

public class PatientRescheduleRequest
{
    /// <summary>"yyyy-MM-dd"</summary>
    public string? BookingDate { get; set; }

    /// <summary>"HH:mm"</summary>
    public string? BookingTime { get; set; }
}

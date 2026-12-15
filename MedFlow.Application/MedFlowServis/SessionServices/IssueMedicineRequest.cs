namespace MedFlow.Application.MedFlowServis.SessionServices;

public class IssueMedicineRequest
{
    public int MedicineId { get; set; }
    public int Quantity { get; set; }

    /// <summary>Hamshira allergiya ogohlantirishini ko'rib, baribir berishni tasdiqladi.</summary>
    public bool AllergyAcknowledged { get; set; }
}

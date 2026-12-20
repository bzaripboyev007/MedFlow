namespace MedFlow.Application.MedFlowServis.SessionServices;

public class IssueMedicineRequest
{
    public int MedicineId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1, 1000, ErrorMessage = "Miqdor 1 dan 1000 gacha bo'lishi kerak.")]
    public int Quantity { get; set; }

    /// <summary>Hamshira allergiya ogohlantirishini ko'rib, baribir berishni tasdiqladi.</summary>
    public bool AllergyAcknowledged { get; set; }
}

namespace MedFlow.Application.MedFlowServis.PharmacyServices;

public class MedicineBatchDto
{
    public long Id { get; set; }
    public int MedicineId { get; set; }
    public string MedicineName { get; set; } = null!;
    public string? BatchNo { get; set; }

    /// <summary>"yyyy-MM-dd".</summary>
    public string ExpiryDate { get; set; } = null!;
    public int ReceivedQty { get; set; }
    public int RemainingQty { get; set; }
    public decimal PurchasePrice { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public bool IsExpired { get; set; }
    public bool IsExpiringSoon { get; set; }
    public int WrittenOffQty { get; set; }
    public DateTimeOffset? WrittenOffAt { get; set; }
}

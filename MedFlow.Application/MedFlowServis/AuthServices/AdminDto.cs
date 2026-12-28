namespace MedFlow.Application.MedFlowServis.AuthServices;

public class AdminDto
{
    public long Id { get; set; }
    public string FullName { get; set; } = null!;
    public string PhoneNumber { get; set; } = null!;
    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>So'rov yuborgan adminning o'zi: uni o'chirib bo'lmaydi.</summary>
    public bool IsMe { get; set; }
}

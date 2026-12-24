#nullable enable
using System.ComponentModel.DataAnnotations;

namespace MedFlow.Application.MedFlowServis.MedicineQaServices;

/// <summary>Bemor haqida maydon ataylab yo'q: modelga faqat savol va yo'riqnoma matni boradi.</summary>
public class AskMedicineRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Dorini tanlang.")]
    public int MedicineId { get; set; }

    [Required(ErrorMessage = "Savol yozing.")]
    [StringLength(300, MinimumLength = 3, ErrorMessage = "Savol 3 dan 300 belgigacha bo'lishi kerak.")]
    public string Question { get; set; } = null!;
}

#nullable enable
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.MedicineQaServices.Concrete;

public interface IMedicineQaService : IStatusGeneric
{
    /// <summary>Ombordagi dori bo'yicha savolga faqat uning yo'riqnomasidan javob beradi.</summary>
    Task<MedicineAnswerDto?> AskAsync(AskMedicineRequest request, CancellationToken ct = default);
}

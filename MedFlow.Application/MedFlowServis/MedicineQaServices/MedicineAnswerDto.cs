#nullable enable
namespace MedFlow.Application.MedFlowServis.MedicineQaServices;

public enum MedicineAnswerKind
{
    /// <summary>Yo'riqnomada javob topilmadi.</summary>
    NotFound,

    /// <summary>AI modeli ulanmagan: javob o'rniga savolga yaqin bo'limlar ko'rsatiladi.</summary>
    PassagesOnly,

    /// <summary>AI javobi, har bir iqtibosi yo'riqnoma bilan solishtirib tekshirilgan.</summary>
    AiAnswer
}

public sealed record MedicineAnswer(MedicineAnswerKind Kind, string Text, IReadOnlyList<LeafletQuote> Quotes);

/// <summary>Yo'riqnomadan aynan ko'chirilgan jumla va u turgan bo'lim.</summary>
public sealed record LeafletQuote(string Section, string Text);

public class MedicineAnswerDto
{
    public MedicineAnswerKind Kind { get; set; }
    public string Answer { get; set; } = null!;
    public List<LeafletQuote> Quotes { get; set; } = new();
    public string MedicineName { get; set; } = null!;
    public string LeafletTitle { get; set; } = null!;
    public string LeafletRevised { get; set; } = null!;
    public string SourceUrl { get; set; } = null!;
    public string Warning { get; set; } = null!;
}

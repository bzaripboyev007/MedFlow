#nullable enable
namespace MedFlow.Application.MedFlowServis.MedicineQaServices;

/// <summary>Bitta dori yo'riqnomasi: matni manbadagidek (inglizcha), tarjima qilinmagan.</summary>
public sealed record Leaflet(
    string Id,
    string Title,
    string Revised,
    string SourceUrl,
    string Form,
    int StrengthMg,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<LeafletSection> Sections);

public sealed record LeafletSection(string Title, string Text);

public sealed record GlossaryEntry(IReadOnlyList<string> Stems, IReadOnlyList<string> Terms);

/// <summary>Qidiruv topgan bo'lak. Number - modelga ko'rsatiladigan manba raqami (1, 2, 3...).</summary>
public sealed record LeafletPassage(int Number, string Section, string Text);

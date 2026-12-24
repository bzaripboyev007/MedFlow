using System.Text.Json;
using MedFlow.Application.MedFlowServis.MedicineQaServices;

namespace MedicineQa.Eval;

/// <summary>questions.json dagi bitta savol va undan kutilgan natija.</summary>
/// <param name="Expected">Kutilgan javob (odam o'qishi uchun).</param>
/// <param name="Sections">Javob turgan yo'riqnoma bo'limlari.</param>
/// <param name="QuoteMustContain">Topilgan matnda bo'lishi shart jumla; "|" - muqobil variantlar.</param>
/// <param name="AnswerMustContain">AI javobida bo'lishi shart raqamlar.</param>
/// <param name="Split">"dev" - sozlashda ishlatiladi, "holdout" - faqat yakuniy o'lchov uchun.</param>
public sealed record EvalQuestion(
    string Id, string Leaflet, string Question, bool Answerable, string Expected,
    IReadOnlyList<string> Sections, string QuoteMustContain, IReadOnlyList<string> AnswerMustContain, string Split)
{
    public static IReadOnlyList<EvalQuestion> LoadAll()
    {
        using var stream = typeof(EvalQuestion).Assembly.GetManifestResourceStream("questions.json")!;
        return JsonSerializer.Deserialize<List<EvalQuestion>>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    /// <summary>Qidiruv to'g'ri bo'limni topdimi va kerakli jumla shu matndami.</summary>
    public bool IsFoundIn(IEnumerable<LeafletPassage> passages)
        => passages.Any(p => Sections.Contains(p.Section) && ContainsFact(p.Text));

    public bool ContainsFact(string text)
        => QuoteMustContain.Split('|').Any(fact => text.Contains(fact, StringComparison.OrdinalIgnoreCase));
}

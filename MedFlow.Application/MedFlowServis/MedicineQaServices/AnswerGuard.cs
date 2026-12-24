#nullable enable
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MedFlow.Application.MedFlowServis.MedicineQaServices;

/// <summary>
/// Model javobiga ishonmaymiz, tekshiramiz. Javob faqat shu shartlarda o'tadi:
///   - kamida bitta iqtibos bor va har biri ko'rsatilgan bo'lakda aynan uchraydi;
///   - javobdagi har bir raqam iqtiboslarda ham bor (o'ylab topilgan doza o'tmaydi).
/// Cheklovi: raqam so'z bilan yozilsa ("to'rtta") yoki tarjima ma'noni buzsa, bu tekshiruv sezmaydi.
/// Shuning uchun asl matn javob yonida doim ko'rsatiladi.
/// </summary>
public static class AnswerGuard
{
    private const int MinQuoteLength = 8;

    private sealed record ModelReply(bool Found, string? Answer, List<ModelQuote>? Quotes);
    private sealed record ModelQuote(int Source, string? Text);

    /// <summary>Tekshiruvdan o'tgan javob yoki null (rejectReason - log uchun).</summary>
    public static MedicineAnswer? Check(string modelJson, IReadOnlyList<LeafletPassage> passages, out string? rejectReason)
    {
        rejectReason = null;
        ModelReply? reply;
        try
        {
            // Ayrim modellar JSON atrofiga matn yoki ```json qo'shib yuboradi
            var start = modelJson.IndexOf('{');
            var end = modelJson.LastIndexOf('}');
            reply = start < 0 || end < start
                ? null
                : JsonSerializer.Deserialize<ModelReply>(modelJson[start..(end + 1)], new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        catch (JsonException)
        {
            reply = null;
        }

        if (reply is null) { rejectReason = "JSON emas"; return null; }
        if (!reply.Found) { rejectReason = "model topmadi"; return null; }
        if (string.IsNullOrWhiteSpace(reply.Answer) || reply.Quotes is not { Count: > 0 }) { rejectReason = "javob yoki iqtibos yo'q"; return null; }

        var quotes = new List<LeafletQuote>();
        foreach (var quote in reply.Quotes)
        {
            var passage = passages.FirstOrDefault(p => p.Number == quote.Source);
            var text = LeafletText.Normalize(quote.Text);
            if (passage is null || text.Length < MinQuoteLength || !LeafletText.HasTerm(LeafletText.Normalize(passage.Text), text))
            {
                rejectReason = "iqtibos yo'riqnomada yo'q";
                return null;
            }

            quotes.Add(new LeafletQuote(passage.Section, quote.Text!.Trim()));
        }

        var known = quotes.SelectMany(q => Numbers(q.Text)).ToHashSet();
        if (Numbers(reply.Answer).Any(number => !known.Contains(number)))
        {
            rejectReason = "javobda iqtibosda yo'q raqam bor";
            return null;
        }

        return new MedicineAnswer(MedicineAnswerKind.AiAnswer, reply.Answer.Trim(), quotes);
    }

    private static IEnumerable<string> Numbers(string text)
        => Regex.Matches(text, @"\d+(?:[.,]\d+)?").Select(m => m.Value.Replace(',', '.'));
}

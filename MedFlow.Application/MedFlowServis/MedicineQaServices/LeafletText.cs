#nullable enable
using System.Text;

namespace MedFlow.Application.MedFlowServis.MedicineQaServices;

/// <summary>Matnni solishtirish uchun bir xil ko'rinishga keltirish.</summary>
public static class LeafletText
{
    /// <summary>Kichik harf, apostrofsiz ("bo'ladi" = "boladi", odamlar ko'pincha tashlab yozadi), qolgan belgilar o'rnida bitta bo'sh joy.</summary>
    public static string Normalize(string? text)
    {
        var sb = new StringBuilder();
        foreach (var c in (text ?? "").ToLowerInvariant())
        {
            if (c is '\'' or '‘' or '’' or '`' or 'ʻ' or 'ʼ') continue;
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }

        return sb.ToString().TrimEnd();
    }

    public static IReadOnlyList<string> Words(string? text)
        => Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>So'z boshidan moslik: "store" -> "stored" topadi, "restore" ni topmaydi.</summary>
    public static bool HasTerm(string normalizedText, string term) => (" " + normalizedText).Contains(" " + term, StringComparison.Ordinal);
}

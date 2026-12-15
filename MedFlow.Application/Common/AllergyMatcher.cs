using System.Text;

namespace MedFlow.Application.Common;

/// <summary>
/// Bemor kartasidagi allergiya matnini dori nomi / ta'sir etuvchi moddasi bilan solishtiradi.
/// Matnli moslashtirish 100% ishonchli emas - shuning uchun natija faqat OGOHLANTIRISH
/// (hamshira tasdiqlab baribir bera oladi), taqiq emas.
/// </summary>
public static class AllergyMatcher
{
    /// <summary>Frontend shu bilan boshlangan xatoni "tasdiqlash" oynasi sifatida ko'rsatadi.</summary>
    public const string ErrorPrefix = "⚠ Allergiya:";

    // "Allergiya yo'q" degan ma'nodagi va umumiy so'zlar - moslik qidirishda e'tiborsiz
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "yoq", "yo'q", "yo‘q", "yo`q", "net", "нет", "none", "no", "nothing", "yoʻq",
        "allergiya", "allergiyasi", "allergik", "аллергия", "allergy",
        "dori", "dorilar", "dorilarga", "doriga", "bor", "mavjud", "emas", "va", "ham",
        "guruhi", "guruh", "группа", "на", "к",
    };

    /// <summary>Allergiya haqiqatan yozilganmi ("yo'q", "-", "нет" - yozilmagan hisoblanadi).</summary>
    public static bool HasAllergies(string? allergies) => Tokens(allergies).Any();

    /// <summary>Mos kelgan allergiya so'zi yoki null.</summary>
    public static string? FindConflict(string? allergies, params string?[] medicineTerms)
    {
        var terms = medicineTerms
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => Normalize(t!))
            .ToList();
        if (terms.Count == 0) return null;

        var termWords = terms.SelectMany(t => Split(t)).Where(w => w.Length >= 4).ToList();

        foreach (var token in Tokens(allergies))
        {
            // To'liq moslik: "sefazolin" ichida "sefazolin" / "penitsillin guruhi" ichida "penitsillin"
            if (terms.Any(t => t.Contains(token)) || termWords.Any(w => token.Contains(w)))
            {
                return token;
            }

            // Imlo farqi (penitsillin / penicillin / пенициллин emas - faqat lotin): 5 harfli o'zak
            if (token.Length >= 6)
            {
                var stem = token[..5];
                if (termWords.Any(w => w.StartsWith(stem, StringComparison.Ordinal)))
                {
                    return token;
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> Tokens(string? allergies)
        => string.IsNullOrWhiteSpace(allergies)
            ? Enumerable.Empty<string>()
            : Split(Normalize(allergies)).Where(w => w.Length >= 4 && !StopWords.Contains(w)).Distinct();

    private static IEnumerable<string> Split(string text)
        => text.Split(text.Where(c => !char.IsLetterOrDigit(c) && c != '\'').Distinct().ToArray(),
                StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim('\''));

    /// <summary>Kichik harf, o'zbekcha apostroflar bir xil, "ts" -> "c" (penitsillin ~ penicillin).</summary>
    private static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Trim().ToLowerInvariant());
        sb.Replace('‘', '\'').Replace('’', '\'').Replace('`', '\'').Replace('ʻ', '\'').Replace('ʼ', '\'');
        sb.Replace("ts", "c").Replace("ks", "x");
        return sb.ToString();
    }
}

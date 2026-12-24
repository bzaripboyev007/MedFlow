#nullable enable
using System.Text.RegularExpressions;

namespace MedFlow.Application.MedFlowServis.MedicineQaServices;

/// <summary>
/// Ombordagi doriga mos yo'riqnomani topadi. Qoida ataylab qattiq: shubha bo'lsa yo'riqnoma berilmaydi.
/// Masalan, 400 mg tabletkaga 200 mg yo'riqnomasidagi "2 tablets" ikki baravar doza bo'lib qoladi,
/// "paratsetamol + kofein" esa boshqa preparat.
/// </summary>
public static class LeafletMatcher
{
    // Faol modda maydonida modda nomi yonida uchraydigan guruh nomlari ("ibuprofen, NSAID")
    private static readonly HashSet<string> GroupWords = new(StringComparer.Ordinal)
    {
        "nsaid", "npvs", "нпвс", "analgetik", "antipiretik", "antigistamin", "guruhi", "guruh", "ppi",
    };

    // Yo'riqnomalar tabletka uchun: boshqa shakllarda doza boshqacha
    private static readonly string[] OtherForms =
    {
        "sirop", "сироп", "suspenz", "суспенз", "sham", "свеч", "ampula", "ампул", "flakon", "флакон", "ineks", "inyek",
        "инъек", "kapsul", "капсул", "gel", "гель", "maz", "мазь", "tomchi", "капли", "krem", "крем", "eritma", "раствор", "ml", "мл",
    };

    public static (Leaflet? Leaflet, string? Error) Find(
        IReadOnlyList<Leaflet> leaflets, string medicineName, string? unit, string? activeIngredient)
    {
        var words = LeafletText.Words(activeIngredient);
        if (words.Count == 0)
            return (null, "Dori kartasida ta'sir etuvchi modda yozilmagan - yo'riqnomani aniq topib bo'lmaydi.");

        var leaflet = leaflets.FirstOrDefault(l => words.Any(l.Aliases.Contains));
        if (leaflet is null)
            return (null, "Bu dorining yo'riqnomasi hali yuklanmagan.");

        var others = words.Where(w => !leaflet.Aliases.Contains(w) && !GroupWords.Contains(w) && !Regex.IsMatch(w, @"^\d*(mg|мг|g|г)?$"));
        if (others.Any() || (activeIngredient ?? "").Contains('+') || medicineName.Contains('+'))
            return (null, "Dori tarkibida boshqa modda ham bor ko'rinadi - bitta moddaning yo'riqnomasi unga to'g'ri kelmaydi.");

        var nameWords = LeafletText.Words(medicineName + " " + unit);
        if (nameWords.Any(w => OtherForms.Any(f => f.Length <= 3 ? w == f || Regex.IsMatch(w, $@"^\d+{f}$") : w.StartsWith(f, StringComparison.Ordinal))))
            return (null, "Yuklangan yo'riqnoma tabletka uchun, bu dori esa boshqa shaklda.");

        var strengths = Regex.Matches($"{medicineName} {activeIngredient}".ToLowerInvariant(), @"(\d+(?:[.,]\d+)?)\s*(mg|мг|g|г)(?!\w)")
            .Select(m => decimal.Parse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture)
                         * (m.Groups[2].Value is "g" or "г" ? 1000 : 1));
        if (strengths.Any(mg => mg != leaflet.StrengthMg))
            return (null, $"Yuklangan yo'riqnoma {leaflet.StrengthMg} mg uchun, bu dorining dozasi boshqa.");

        return (leaflet, null);
    }
}

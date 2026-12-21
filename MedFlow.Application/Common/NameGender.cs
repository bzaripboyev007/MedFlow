using MedFlow.Domain.Enums;

namespace MedFlow.Application.Common;

/// <summary>
/// Ism-familiyadan jinsni taxmin qiladi: "Karimova", "qizi" - ayol, "Karimov", "o'g'li" - erkak,
/// ko'p uchraydigan ismlar esa ro'yxatdan. Belgi topilmasa yoki belgilar bir-biriga zid bo'lsa - null,
/// ya'ni xato deb hisoblanmaydi (kamdan-kam ismli xodimni to'sib qo'ymaslik uchun).
/// </summary>
public static class NameGender
{
    public const string FemaleNameMessage = "Jinsi to'g'ri emas: ism-familiya ayol kishiga tegishli, lekin \"Erkak\" tanlangan.";
    public const string MaleNameMessage = "Jinsi to'g'ri emas: ism-familiya erkak kishiga tegishli, lekin \"Ayol\" tanlangan.";

    private static readonly string[] FemaleMarkers = { "qizi", "kizi", "қizi", "қизи", "кизи" };
    private static readonly string[] MaleMarkers = { "ogli", "ugli", "ўғли", "угли" };
    private static readonly string[] FemaleEndings = { "ova", "eva", "ovna", "evna", "ова", "ева", "ёва", "овна", "евна" };
    private static readonly string[] MaleEndings = { "ov", "ev", "ovich", "evich", "ов", "ев", "ёв", "ович", "евич" };

    private static readonly HashSet<string> FemaleNames = Words(
        "asal barno charos dildora dilafruz dilbar dildor dilfuza dilnavoz dilnoza dilorom dilrabo dilshoda durdona " +
        "farangiz fariza farida feruza fotima gavhar gulbahor gulchehra gulnora gulnoza guli guzal hilola iroda kamola " +
        "komila lobar lola laylo madina mahliyo malika malohat marjona maftuna mavluda mohira mohinur mohigul munisa " +
        "munira muhabbat muslima muxlisa muhlisa nafisa nargiza nasiba nigora nilufar nodira nozima oydin oysha ozoda parizoda " +
        "rano rayhona robiya ruxshona ruhshona sabina sabohat sadoqat saida sevara sevinch sevinj shahnoza shahlo shahzoda " +
        "shoira shohida sitora umida xadicha xolida yulduz zamira zarina zebo zilola ziyoda zuhra zulfiya zulayho " +
        "aziza aysha anora adiba mukarrama matluba maryam mariya anna elena olga irina svetlana natalya nigina");

    private static readonly HashSet<string> MaleNames = Words(
        "abdulla abdulaziz abdurahmon abror abdulloh akbar akmal akrom alisher aliyor anvar asadbek asror aziz azizbek azamat " +
        "bahodir bahrom baxtiyor behruz behzod bekzod bobur botir bunyod davron davlat diyor diyorbek dilmurod dilshod " +
        "doniyor eldor elyor erkin farhod farrux faxriddin firdavs hasan husan hamid ibrohim ikrom ilhom islom ismoil " +
        "izzat jahongir jamshid jasur javohir javlon kamol kamron karim komil lochin mansur mirzo muhammad muhammadali " +
        "murod muzaffar nodir nodirbek odil olim oybek otabek oxunjon ravshan rustam sanjar sardor sarvar shahzod sherzod " +
        "shohruh shoxrux shuxrat shuhrat sirojiddin sobir suhrob temur timur tohir ulugbek umar umid usmon xasan xusan " +
        "xurshid xusniddin yusuf zafar zohid zokir aleksandr aleksey andrey dmitriy sergey ivan");

    /// <summary>Ism-familiya aniq boshqa jinsga tegishli bo'lsa xato matni, aks holda null.</summary>
    public static string? MismatchMessage(string? fullName, Gender? gender)
    {
        if (gender is null || Guess(fullName) is not { } guessed || guessed == gender) return null;
        return guessed == Gender.Female ? FemaleNameMessage : MaleNameMessage;
    }

    public static Gender? Guess(string? fullName)
    {
        // O'zbekcha tutuq belgisi turlicha yoziladi (', `, ‘, ’, ʻ) - hammasini olib tashlaymiz: "o'g'li" -> "ogli"
        var cleaned = new string((fullName ?? "").ToLowerInvariant()
            .Where(c => char.IsLetter(c) && !IsApostrophe(c) || char.IsWhiteSpace(c) || c == '-').ToArray());
        var words = cleaned.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        // "Malika Karim qizi": otasining ismi erkakcha, shuning uchun qizi/o'g'li hal qiluvchi
        if (words.Any(FemaleMarkers.Contains)) return Gender.Female;
        if (words.Any(MaleMarkers.Contains)) return Gender.Male;

        var female = words.Any(w => EndsWithAny(w, FemaleEndings) || IsKnown(w, FemaleNames));
        var male = words.Any(w => EndsWithAny(w, MaleEndings) || IsKnown(w, MaleNames));
        if (female == male) return null;
        return female ? Gender.Female : Gender.Male;
    }

    private static bool IsApostrophe(char c) => c is '\u02BB' or '\u02BC' or '\u02B9';

    private static bool EndsWithAny(string word, string[] endings)
        => word.Length >= 5 && endings.Any(e => word.EndsWith(e, StringComparison.Ordinal));

    // "Malikaxon", "Sardorjon" - qo'shimchasiz ham tekshiriladi
    private static bool IsKnown(string word, HashSet<string> names)
        => names.Contains(word)
           || (word.Length > 5 && (word.EndsWith("xon", StringComparison.Ordinal) || word.EndsWith("jon", StringComparison.Ordinal))
               && names.Contains(word[..^3]));

    private static HashSet<string> Words(string list) => list.Split(' ').ToHashSet(StringComparer.Ordinal);
}

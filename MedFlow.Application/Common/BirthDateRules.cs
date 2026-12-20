namespace MedFlow.Application.Common;

/// <summary>Tug'ilgan sana tekshiruvi: kelajakda yoki aql bovar qilmaydigan darajada eski bo'lmasin.</summary>
public static class BirthDateRules
{
    public static string? Validate(DateTime birthDate)
    {
        var date = DateOnly.FromDateTime(birthDate);
        if (date > ClinicClock.Today) return "Tug'ilgan sana kelajakda bo'lishi mumkin emas.";
        if (date < new DateOnly(1900, 1, 1)) return "Tug'ilgan sana noto'g'ri.";
        return null;
    }
}

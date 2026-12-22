#nullable enable
namespace MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;

/// <summary>
/// Berilgan vaqtda bo'sh, mos hamshiralar (o'sha kuni eng kam bandi birinchi). Hech kim bo'sh bo'lmasa -
/// Suggestions'da shu tur va jinsdagi hamshiraning eng yaqin bo'sh vaqtlari.
/// </summary>
public class AvailableNursesDto
{
    public List<AvailableNurseItem> Nurses { get; set; } = new();
    public List<SuggestedTime> Suggestions { get; set; } = new();
}

public class AvailableNurseItem
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
}

public class SuggestedTime
{
    /// <summary>"yyyy-MM-dd".</summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>"HH:mm".</summary>
    public string Time { get; set; } = string.Empty;
}

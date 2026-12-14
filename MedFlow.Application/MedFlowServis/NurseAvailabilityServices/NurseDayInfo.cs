namespace MedFlow.Application.MedFlowServis.NurseAvailabilityServices;

/// <summary>Hamshiraning bir kundagi ish holati (bron formasida vaqt tanlashdan oldin ko'rsatiladi).</summary>
public class NurseDayInfo
{
    public bool OnLeave { get; set; }
    public string? LeaveReason { get; set; }

    /// <summary>Hamshiraga haftalik jadval belgilanganmi. false - ish vaqti cheklanmagan.</summary>
    public bool HasSchedule { get; set; }
    public bool IsWorkingDay { get; set; }

    /// <summary>"HH:mm" yoki null (jadval yo'q / dam olish kuni).</summary>
    public string? Start { get; set; }
    public string? End { get; set; }
}

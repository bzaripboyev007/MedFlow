namespace MedFlow.Application.MedFlowServis.NurseServices;

/// <summary>Haftalik jadvalning bir kuni. DayOfWeek: 1 = Dushanba ... 7 = Yakshanba. Vaqt "HH:mm".</summary>
public class NurseScheduleDayDto
{
    public int DayOfWeek { get; set; }
    public string Start { get; set; } = null!;
    public string End { get; set; } = null!;
}

/// <summary>Haftalik jadvalni to'liq almashtirish. Bo'sh ro'yxat - jadval olib tashlanadi (cheklovsiz).</summary>
public class SetNurseScheduleRequest
{
    public List<NurseScheduleDayDto> Days { get; set; } = new();
}

public class NurseLeaveDto
{
    public int Id { get; set; }

    /// <summary>"yyyy-MM-dd".</summary>
    public string FromDate { get; set; } = null!;
    public string ToDate { get; set; } = null!;
    public string? Reason { get; set; }
}

public class AddNurseLeaveRequest
{
    /// <summary>"yyyy-MM-dd".</summary>
    public string FromDate { get; set; } = null!;
    public string ToDate { get; set; } = null!;
    public string? Reason { get; set; }
}

/// <summary>
/// Jadval/ta'til saqlangandan keyingi natija. Conflicts - endi hamshira ishlamaydigan vaqtga tushib qolgan
/// faol bron va seanslar: admin ularni boshqa hamshiraga o'tkazishi yoki bemor bilan kelishishi kerak.
/// </summary>
public class NurseScheduleResultDto
{
    public List<NurseScheduleDayDto> Schedule { get; set; } = new();
    public List<NurseLeaveDto> Leaves { get; set; } = new();
    public List<string> Conflicts { get; set; } = new();
}

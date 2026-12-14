namespace MedFlow.Application.Common;

public static class SchedulingConstants
{
    public const int DefaultSessionDurationMinutes = 30;
    /// <summary>Uyga tashrifdan keyin/oldin hamshiraning yo'lga ketadigan vaqti (daqiqa).</summary>
    public const int HomeVisitTravelBufferMinutes = 40;
    public const int MissedSessionGraceMinutes = 60;
    public const int RescheduleShiftDays = 1;
    public const int ExpirySoonThresholdDays = 30;
}

namespace MedFlow.Application.Common;

public static class SchedulingConstants
{
    public const int DefaultSessionDurationMinutes = 30;
    /// <summary>Uyga tashrifdan keyin/oldin hamshiraning yo'lga ketadigan vaqti (daqiqa).</summary>
    public const int HomeVisitTravelBufferMinutes = 40;
    public const int MissedSessionGraceMinutes = 60;
    public const int RescheduleShiftDays = 1;

    /// <summary>
    /// Bemor seans/bronni o'zi ko'chirishi yoki bekor qilishi uchun eng kamida shuncha daqiqa oldin aytishi kerak.
    /// Eslatma 60 daqiqa oldin keladi, uyga tashrifda hamshira ~40 daqiqa oldin yo'lga chiqadi.
    /// </summary>
    public const int MinPatientChangeNoticeMinutes = 45;
    public const int ExpirySoonThresholdDays = 30;
}

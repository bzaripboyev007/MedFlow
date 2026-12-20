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

    /// <summary>Bemor bitta kurs davomida seansni o'zi necha marta ko'chira oladi (undan ko'pi - klinika orqali).</summary>
    public const int MaxPatientPostponesPerCourse = 3;
    public const int ExpirySoonThresholdDays = 30;

    // Kurs chegaralari: cheklanmagan qiymat (masalan 1 000 000 kun) millionlab seans yaratib serverni yiqitardi.
    public const int MaxCourseDurationDays = 90;
    public const int MaxTimesPerDay = 6;
    public const int MaxCourseStartDaysAhead = 60;

    /// <summary>Bemor o'zi ochishi mumkin bo'lgan bir vaqtdagi ochiq (Pending/Active/Paused) kurslar soni.</summary>
    public const int MaxOpenCoursesPerPatient = 3;
}

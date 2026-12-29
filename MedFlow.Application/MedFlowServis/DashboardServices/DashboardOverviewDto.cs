using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.DashboardServices;

/// <summary>Admin bosh sahifasi uchun hamma narsa bitta so'rovda.</summary>
public class DashboardOverviewDto
{
    public DashboardSummaryDto Summary { get; set; } = null!;

    /// <summary>Kartalardagi chiziqlar: oxirgi 14 kun (oxirgisi - bugun).</summary>
    public DashboardTrendsDto Trends { get; set; } = null!;

    /// <summary>Bugun yoki keyingi kunlardagi, hali "Yangi" holatida turgan bronlar.</summary>
    public int PendingCount { get; set; }

    /// <summary>Bugun yoki keyingi kunlardagi ochiq uyga chaqiruvlar.</summary>
    public int HomeCallsCount { get; set; }

    /// <summary>Bugungi jadvalda hali yakunlanmagan tashriflar.</summary>
    public int TodayOpenCount { get; set; }

    public PatientFlowDto PatientFlow { get; set; } = null!;
    public List<ScheduleItemDto> TodaySchedule { get; set; } = new();
    public List<RecentOrderDto> RecentOrders { get; set; } = new();
    public List<DashboardNotificationDto> Notifications { get; set; } = new();
}

public class DashboardTrendsDto
{
    public List<string> Days { get; set; } = new();
    /// <summary>Shu kunga qilingan bronlar.</summary>
    public List<int> Bookings { get; set; } = new();
    /// <summary>Kun oxiridagi jami bemor yozuvlari.</summary>
    public List<int> Patients { get; set; } = new();
    /// <summary>Shu kuni ishi bo'lgan hamshiralar.</summary>
    public List<int> WorkingNurses { get; set; } = new();
    /// <summary>Shu kuni kelib tushgan yangi bronlar.</summary>
    public List<int> NewOrders { get; set; } = new();
    public List<decimal> Revenue { get; set; } = new();
}

/// <summary>Shu hafta dushanbadan bugungacha bo'lgan bronlar (bekor qilinganlarsiz): bolalar va kattalar.</summary>
public class PatientFlowDto
{
    public int Total { get; set; }
    public int Children { get; set; }
    public int Adults { get; set; }
    /// <summary>O'tgan haftaning xuddi shu kunlari (dushanbadan shu hafta kunigacha).</summary>
    public int PreviousTotal { get; set; }
}

public class ScheduleItemDto
{
    /// <summary>"booking" yoki "session" (kurs seansi).</summary>
    public string Kind { get; set; } = null!;
    public long Id { get; set; }
    public string Time { get; set; } = null!;
    public string PatientName { get; set; } = null!;
    /// <summary>"home", "clinic" yoki kurs xizmatining nomi.</summary>
    public string Service { get; set; } = null!;
    public string NurseName { get; set; } = null!;
    public string Status { get; set; } = null!;
    /// <summary>Hali yakunlanmagan (kutilayotgan yoki jarayondagi).</summary>
    public bool IsOpen { get; set; }
}

public class RecentOrderDto
{
    public long Id { get; set; }
    public string FullName { get; set; } = null!;
    /// <summary>"home" yoki "clinic".</summary>
    public string ServiceType { get; set; } = null!;
    /// <summary>Xizmat + berilgan dorilar.</summary>
    public decimal Total { get; set; }
    public decimal PaidTotal { get; set; }
    /// <summary>To'lov usullari, kelish tartibida (yarmi naqd, yarmi karta bo'lsa - ikkitasi).</summary>
    public List<PaymentMethod> PaymentMethods { get; set; } = new();
    public string Status { get; set; } = null!;
}

public class DashboardNotificationDto
{
    /// <summary>O'zgarmas kalit ("unconfirmed-12"): frontend "ko'rilgan"ni shu bo'yicha eslab qoladi.</summary>
    public string Key { get; set; } = null!;
    /// <summary>unconfirmed | low-stock | new-patient | next-visit</summary>
    public string Type { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? Detail { get; set; }
    public long RefId { get; set; }
    /// <summary>"HH:mm" (klinika soati); vaqti yo'q xabarda (kam qolgan dori) null.</summary>
    public string? Time { get; set; }
}

/// <summary>Tashriflar grafigi: hafta va oyda kunlar, yilda oylar bo'yicha.</summary>
public class VisitStatsDto
{
    public string Period { get; set; } = null!;
    public string From { get; set; } = null!;
    public string To { get; set; } = null!;
    public int TotalCount { get; set; }
    public decimal TotalRevenue { get; set; }
    public List<VisitPointDto> Points { get; set; } = new();
}

public class VisitPointDto
{
    /// <summary>Kun ("yyyy-MM-dd"); yil grafigida - oyning birinchi kuni.</summary>
    public string Date { get; set; } = null!;
    /// <summary>Bronlar soni (bekor qilinganlarsiz).</summary>
    public int Count { get; set; }
    /// <summary>Bemor kelgan bronlar tushumi (xizmat + yo'l haqi + dorilar).</summary>
    public decimal Revenue { get; set; }
}

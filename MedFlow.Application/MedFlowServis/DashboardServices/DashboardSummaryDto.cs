namespace MedFlow.Application.MedFlowServis.DashboardServices;

/// <summary>Admin paneli kartalaridagi sonlar - to'liq ro'yxatlar o'rniga bitta yengil so'rov.</summary>
public class DashboardSummaryDto
{
    public int TodayBookingsCount { get; set; }
    public int PatientsCount { get; set; }
    public int ActiveNursesCount { get; set; }
    public int TotalNursesCount { get; set; }
    public int LowStockCount { get; set; }
    /// <summary>Bronlardan kutilayotgan tushum (xizmat + yo'l + berilgan dorilar).</summary>
    public decimal TodayRevenue { get; set; }

    // Kurslar (seanslar) - tizimning asosiy qismi
    /// <summary>Shu kunga rejalashtirilgan seanslar (bekor qilinganlarsiz).</summary>
    public int TodaySessionsCount { get; set; }
    public int TodaySessionsDoneCount { get; set; }
    public int TodayMissedCount { get; set; }
    public int ActiveCoursesCount { get; set; }

    /// <summary>Shu kuni kurslar uchun haqiqatda olingan pul (Payments).</summary>
    public decimal TodayPaymentsTotal { get; set; }

    /// <summary>Shu kuni bronlar bo'yicha haqiqatda kelgan pul (avans + qisman + qoldiq).</summary>
    public decimal TodayBookingPaymentsTotal { get; set; }

    /// <summary>Qarzdorlar: yakunlangan, lekin to'liq to'lanmagan bronlar soni va jami qarz.</summary>
    public int DebtorsCount { get; set; }
    public decimal TotalDebt { get; set; }
}

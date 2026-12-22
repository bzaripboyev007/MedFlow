using MedFlow.Domain.Enums;

namespace MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;

public interface INurseAvailabilityService
{
    /// <summary>Hamshira berilgan barcha vaqtlarda bo'shmi (mavjud band seanslar/bronlar bilan to'qnashmaydimi).</summary>
    /// <param name="excludeCourseId">Shu kursning o'z seanslari bandlik deb hisoblanmaydi (kursni surishda kerak).</param>
    /// <param name="newIsHome">Yangi tashrif uyga bo'lsa - hamshiraning yo'l vaqti ham hisobga olinadi.</param>
    Task<bool> IsAvailableForAllAsync(int nurseId, IEnumerable<DateTimeOffset> times, CancellationToken ct = default, long? excludeCourseId = null, bool newIsHome = false, long? excludeBookingId = null);

    /// <summary>
    /// Hamshiraning bir kunda band bo'lgan vaqt oynalari (seanslar + faol bronlar).
    /// <c>NursesController.GetAvailability</c> va <c>NurseService.GetAvailabilityAsync</c> bir xil
    /// mantiq bilan ishlashi uchun yagona manba shu metod (X-8 ning controller oqimi).
    /// </summary>
    Task<List<(DateTimeOffset From, DateTimeOffset To)>> GetBusySlotsAsync(int nurseId, DateTime date, CancellationToken ct = default);

    /// <summary>
    /// Ish jadvali va ta'til bo'yicha tekshiruv. Muammo bo'lsa - foydalanuvchiga ko'rsatiladigan sabab
    /// ("Hamshira 20.12.2026 kuni ishlamaydi (ta'til)..."), aks holda null.
    /// </summary>
    Task<string?> GetWorkTimeProblemAsync(int nurseId, IEnumerable<DateTimeOffset> times, CancellationToken ct = default);

    /// <summary>
    /// Berilgan vaqtda bo'sh va mos (turi, jinsi, faol) hamshiralar. Tartib: o'sha kuni bandligi eng kami
    /// birinchi, teng bo'lsa reytingi yuqorisi. <paramref name="excludeNurseIds"/> - ko'rib chiqilmaydiganlar.
    /// </summary>
    Task<List<FreeNurse>> FindFreeNursesAsync(NurseType type, Gender? gender, DateTimeOffset slot, bool isHome,
        IReadOnlyCollection<int>? excludeNurseIds = null, CancellationToken ct = default);

    /// <summary>
    /// Shu tur va jinsdagi kamida bitta hamshira bo'sh bo'lgan eng yaqin vaqtlar (<paramref name="from"/> dan
    /// keyin, 30 daqiqa qadam bilan, 7 kun ichida). Bo'sh hamshira topilmaganda bemorga taklif qilinadi.
    /// </summary>
    Task<List<DateTimeOffset>> SuggestFreeTimesAsync(NurseType type, Gender? gender, DateTimeOffset from, bool isHome,
        int count = 6, CancellationToken ct = default);

    /// <summary>Hamshiraning bir kundagi ish holati: ta'tildami, ish vaqti qanday (bron formasi uchun).</summary>
    Task<NurseDayInfo> GetDayInfoAsync(int nurseId, DateOnly day, CancellationToken ct = default);
}

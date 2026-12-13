namespace MedFlow.Application.MedFlowServis.NurseAvailabilityServices.Concrete;

public interface INurseAvailabilityService
{
    /// <summary>Hamshira berilgan barcha vaqtlarda bo'shmi (mavjud band seanslar/bronlar bilan to'qnashmaydimi).</summary>
    /// <param name="excludeCourseId">Shu kursning o'z seanslari bandlik deb hisoblanmaydi (kursni surishda kerak).</param>
    Task<bool> IsAvailableForAllAsync(int nurseId, IEnumerable<DateTimeOffset> times, CancellationToken ct = default, long? excludeCourseId = null);

    /// <summary>
    /// Hamshiraning bir kunda band bo'lgan vaqt oynalari (seanslar + faol bronlar).
    /// <c>NursesController.GetAvailability</c> va <c>NurseService.GetAvailabilityAsync</c> bir xil
    /// mantiq bilan ishlashi uchun yagona manba shu metod (X-8 ning controller oqimi).
    /// </summary>
    Task<List<(DateTimeOffset From, DateTimeOffset To)>> GetBusySlotsAsync(int nurseId, DateTime date, CancellationToken ct = default);
}

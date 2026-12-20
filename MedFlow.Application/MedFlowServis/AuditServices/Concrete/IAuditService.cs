using MedFlow.Application.Common;

namespace MedFlow.Application.MedFlowServis.AuditServices.Concrete;

public interface IAuditService
{
    Task<PagedResultDto<AuditLogDto>> ListAsync(AuditFilterRequest request, CancellationToken ct = default);

    /// <summary>Logda o'zgarish qilgan foydalanuvchilar ("Kim" filtri uchun).</summary>
    Task<List<AuditUserDto>> UsersAsync(CancellationToken ct = default);

    /// <summary>Logda uchraydigan entity nomlari (filtr uchun).</summary>
    Task<List<string>> EntitiesAsync(CancellationToken ct = default);
}

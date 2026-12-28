using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.AuthServices.Concrete;

public interface IAdminService : IStatusGeneric
{
    Task<List<AdminDto>> ListAsync(long callerId, CancellationToken ct = default);

    /// <summary>Adminni o'chiradi va qolganlar ro'yxatini qaytaradi. Xato bo'lsa null.</summary>
    Task<List<AdminDto>?> RemoveAsync(long id, long callerId, CancellationToken ct = default);
}

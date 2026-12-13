namespace MedFlow.Application.MedFlowServis.EnumStatusServices.Concrete;

public interface IEnumStatusService
{
    /// <summary>ADM.ENUM_STATUS spravochnigidagi barcha statuslar (ID bo'yicha tartiblangan).</summary>
    Task<List<EnumStatusDto>> GetListAsync(CancellationToken ct = default);
}

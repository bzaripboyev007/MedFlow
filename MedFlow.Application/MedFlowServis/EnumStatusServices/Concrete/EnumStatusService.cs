using MedFlow.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.MedFlowServis.EnumStatusServices.Concrete;

public class EnumStatusService : IEnumStatusService
{
    private readonly IUnitOfWork _uow;

    public EnumStatusService(IUnitOfWork uow)
    {
        _uow = uow;
    }

    public async Task<List<EnumStatusDto>> GetListAsync(CancellationToken ct = default)
        => await _uow.EnumStatuses.Query()
            .OrderBy(s => s.Id)
            .Select(s => new EnumStatusDto
            {
                Id = s.Id,
                Code = s.Code,
                NameRu = s.NameRu,
                NameUzCyrl = s.NameUzCyrl,
                NameUz = s.NameUz,
                NameEn = s.NameEn
            })
            .ToListAsync(ct);
}

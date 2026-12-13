using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Repositories.Base;

namespace MedFlow.DataLayer.Repository.Repositories.EnumStatus;

public class EnumStatusRepository : BaseEntityRepository<Domain.Entities.EnumStatus, int>, IEnumStatusRepository
{
    public EnumStatusRepository(MedFlowDbContext context) : base(context)
    {
    }
}

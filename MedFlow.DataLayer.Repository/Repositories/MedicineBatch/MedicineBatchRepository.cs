using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Repositories.Base;

namespace MedFlow.DataLayer.Repository.Repositories.MedicineBatch;

public class MedicineBatchRepository : BaseEntityRepository<Domain.Entities.MedicineBatch, long>, IMedicineBatchRepository
{
    public MedicineBatchRepository(MedFlowDbContext context) : base(context)
    {
    }
}

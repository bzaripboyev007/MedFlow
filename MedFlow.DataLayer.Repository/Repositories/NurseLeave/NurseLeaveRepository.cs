using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Repositories.Base;

namespace MedFlow.DataLayer.Repository.Repositories.NurseLeave;

public class NurseLeaveRepository : BaseEntityRepository<Domain.Entities.NurseLeave, int>, INurseLeaveRepository
{
    public NurseLeaveRepository(MedFlowDbContext context) : base(context)
    {
    }
}

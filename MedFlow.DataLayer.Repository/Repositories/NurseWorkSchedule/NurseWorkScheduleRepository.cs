using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Repositories.Base;

namespace MedFlow.DataLayer.Repository.Repositories.NurseWorkSchedule;

public class NurseWorkScheduleRepository : BaseEntityRepository<Domain.Entities.NurseWorkSchedule, int>, INurseWorkScheduleRepository
{
    public NurseWorkScheduleRepository(MedFlowDbContext context) : base(context)
    {
    }
}

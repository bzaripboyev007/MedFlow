using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Repositories.Base;

namespace MedFlow.DataLayer.Repository.Repositories.NurseFeedback;

public class NurseFeedbackRepository : BaseEntityRepository<Domain.Entities.NurseFeedback, long>, INurseFeedbackRepository
{
    public NurseFeedbackRepository(MedFlowDbContext context) : base(context)
    {
    }
}

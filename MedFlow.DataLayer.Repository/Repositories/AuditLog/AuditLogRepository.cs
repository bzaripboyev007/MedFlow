using MedFlow.Application.Common.Interfaces.Repositories;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.DataLayer.Repository.Repositories.Base;

namespace MedFlow.DataLayer.Repository.Repositories.AuditLog;

public class AuditLogRepository : BaseEntityRepository<Domain.Entities.AuditLog, long>, IAuditLogRepository
{
    public AuditLogRepository(MedFlowDbContext context) : base(context)
    {
    }
}

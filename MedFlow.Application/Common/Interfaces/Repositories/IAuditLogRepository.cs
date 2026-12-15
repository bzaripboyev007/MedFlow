using MedFlow.Domain.Entities;

namespace MedFlow.Application.Common.Interfaces.Repositories;

public interface IAuditLogRepository : IBaseRepository<AuditLog, long>
{
}

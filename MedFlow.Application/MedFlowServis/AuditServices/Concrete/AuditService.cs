using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedFlow.Application.MedFlowServis.AuditServices.Concrete;

public class AuditService : IAuditService
{
    private readonly IUnitOfWork _uow;

    public AuditService(IUnitOfWork uow) => _uow = uow;

    public async Task<PagedResultDto<AuditLogDto>> ListAsync(AuditFilterRequest request, CancellationToken ct = default)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 200);

        var query = _uow.AuditLogs.Query().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Entity))
            query = query.Where(a => a.Entity == request.Entity);
        if (!string.IsNullOrWhiteSpace(request.EntityId))
            query = query.Where(a => a.EntityId == request.EntityId.Trim());
        if (request.UserId is not null)
            query = query.Where(a => a.UserId == request.UserId);
        if (!string.IsNullOrWhiteSpace(request.Action))
            query = query.Where(a => a.Action == request.Action);

        // CreatedAt - haqiqiy UTC; mahalliy kun chegaralarini UTC'ga o'tkazamiz
        if (request.From is { } from)
        {
            var fromUtc = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) - ClinicClock.UtcOffset;
            query = query.Where(a => a.CreatedAt >= fromUtc);
        }
        if (request.To is { } to)
        {
            var toUtc = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) - ClinicClock.UtcOffset;
            query = query.Where(a => a.CreatedAt < toUtc);
        }

        var total = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogDto
            {
                Id = a.Id,
                UserId = a.UserId,
                UserName = a.User != null ? a.User.FullName : null,
                UserRole = a.User != null ? a.User.Role.ToString() : null,
                Entity = a.Entity,
                EntityId = a.EntityId,
                Action = a.Action,
                Changes = a.Changes,
                CreatedAt = a.CreatedAt,
            })
            .ToListAsync(ct);

        foreach (var r in rows)
            r.CreatedAt = r.CreatedAt.ToOffset(ClinicClock.UtcOffset);

        return new PagedResultDto<AuditLogDto> { Items = rows, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task<List<AuditUserDto>> UsersAsync(CancellationToken ct = default)
    {
        var ids = _uow.AuditLogs.Query().Where(a => a.UserId != null).Select(a => a.UserId!.Value).Distinct();
        var users = await _uow.Users.Query()
            // Filtrda faqat xodimlar: Admin va hamshiralar (bemorlar ro'yxatga chiqmaydi)
            .Where(u => ids.Contains(u.Id)
                        && (u.Role == UserRole.Admin || u.Role == UserRole.RemovedAdmin || u.Role == UserRole.AdultNurse || u.Role == UserRole.PediatricNurse))
            .OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName, u.Role })
            .ToListAsync(ct);
        return users.Select(u => new AuditUserDto { Id = u.Id, FullName = u.FullName, Role = u.Role.ToString() }).ToList();
    }

    public Task<List<string>> EntitiesAsync(CancellationToken ct = default)
        => _uow.AuditLogs.Query().Select(a => a.Entity).Distinct().OrderBy(e => e).ToListAsync(ct);
}

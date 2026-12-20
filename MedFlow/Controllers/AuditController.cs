using MedFlow.Application.Common;
using MedFlow.Application.MedFlowServis.AuditServices;
using MedFlow.Application.MedFlowServis.AuditServices.Concrete;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

/// <summary>Kim, qachon, nimani o'zgartirdi - faqat Admin.</summary>
[ApiController]
[Route("[controller]/[action]")]
[Authorize(Roles = RoleGroups.Admin)]
public class AuditController : ApiControllerBase
{
    private readonly IAuditService _audit;

    public AuditController(IAuditService audit) => _audit = audit;

    [HttpGet]
    public async Task<ActionResult<PagedResultDto<AuditLogDto>>> List([FromQuery] AuditFilterRequest request, CancellationToken ct)
        => Ok(await _audit.ListAsync(request, ct));

    [HttpGet]
    public async Task<ActionResult<List<AuditUserDto>>> Users(CancellationToken ct)
        => Ok(await _audit.UsersAsync(ct));

    [HttpGet]
    public async Task<ActionResult<List<string>>> Entities(CancellationToken ct)
        => Ok(await _audit.EntitiesAsync(ct));
}

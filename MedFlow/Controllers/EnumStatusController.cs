using MedFlow.Application.MedFlowServis.EnumStatusServices;
using MedFlow.Application.MedFlowServis.EnumStatusServices.Concrete;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Controllers;

/// <summary>Statuslar spravochnigi (ADM.ENUM_STATUS) - frontend ID'ni nomga aylantirish uchun oladi.</summary>
[ApiController]
[Route("[controller]/[action]")]
[Authorize]
public class EnumStatusController : ApiControllerBase
{
    private readonly IEnumStatusService _statuses;

    public EnumStatusController(IEnumStatusService statuses)
    {
        _statuses = statuses;
    }

    [HttpGet]
    public async Task<List<EnumStatusDto>> GetList(CancellationToken ct)
        => await _statuses.GetListAsync(ct);
}

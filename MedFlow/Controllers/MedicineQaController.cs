using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.MedicineQaServices;
using MedFlow.Application.MedFlowServis.MedicineQaServices.Concrete;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedFlow.Controllers;

/// <summary>Dori yo'riqnomasi bo'yicha savol-javob (sinov). Faqat xodimlar uchun, bemorga ochiq emas.</summary>
[ApiController]
[Route("[controller]/[action]")]
[Authorize(Policy = PermissionCode.MedicineView)]
public class MedicineQaController : ApiControllerBase
{
    private readonly IMedicineQaService _qa;

    public MedicineQaController(IMedicineQaService qa)
    {
        _qa = qa;
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.MedicineQa)]
    public async Task<ActionResult<MedicineAnswerDto>> Ask([FromBody] AskMedicineRequest request, CancellationToken ct)
        => FromStatus(await _qa.AskAsync(request, ct), _qa);
}

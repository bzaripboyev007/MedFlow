using MedFlow.Application.Common;
using MedFlow.Application.Common.Permissions;
using MedFlow.Application.MedFlowServis.ServiceTypeServices;
using MedFlow.Application.MedFlowServis.ServiceTypeServices.Concrete;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MedFlow.Auth;
using Microsoft.Extensions.Options;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
public class ServiceTypesController : ApiControllerBase
{
    private readonly IServiceTypeService _serviceTypes;
    private readonly PricingOptions _pricing;

    public ServiceTypesController(IServiceTypeService serviceTypes, IOptions<PricingOptions> pricing)
    {
        _serviceTypes = serviceTypes;
        _pricing = pricing.Value;
    }

    /// <summary>Narxlar (yo'l haqi, standart tashrif narxi) - frontend o'zida nusxa saqlamasin.</summary>
    [HttpGet]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.PublicRead)]
    public ActionResult<PricingOptions> Pricing() => Ok(_pricing);

    [HttpPost]
    [Authorize(Policy = PermissionCode.ServiceTypeCreate)]
    public async Task<ActionResult<ServiceTypeDto>> Create([FromBody] CreateServiceTypeRequest request, CancellationToken ct)
    {
        var result = await _serviceTypes.CreateAsync(request, ct);
        if (!_serviceTypes.IsValid)
        {
            return FromStatus(result, _serviceTypes);
        }

        return CreatedAtAction(nameof(GetById), new { id = result!.Id }, result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ServiceTypeDto>> GetById(int id, CancellationToken ct)
    {
        var result = await _serviceTypes.GetByIdAsync(id, ct);
        return FromStatus(result, _serviceTypes);
    }

    [HttpGet]
    public async Task<ActionResult<List<ServiceTypeDto>>> List(CancellationToken ct)
    {
        var result = await _serviceTypes.ListAsync(ct);
        return FromStatus(result, _serviceTypes);
    }
}

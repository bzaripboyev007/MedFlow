using MedFlow.Application.MedFlowServis.AuthServices;
using MedFlow.Application.MedFlowServis.AuthServices.Concrete;
using MedFlow.Application.MedFlowServis.OtpServices;
using MedFlow.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace MedFlow.Controllers;

[ApiController]
[Route("[controller]/[action]")]
[EnableRateLimiting(RateLimitPolicies.Auth)]
[AllowAnonymous]
public class AuthController : ApiControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth)
    {
        _auth = auth;
    }

    [HttpPost]
    public async Task<ActionResult<AuthResultDto>> RegisterPatient([FromBody] RegisterPatientRequest request, CancellationToken ct)
    {
        var result = await _auth.RegisterPatientAsync(request, ct);
        return FromStatus(result, _auth);
    }

    [HttpPost]
    public async Task<ActionResult<AuthResultDto>> RegisterAdmin([FromBody] RegisterAdminRequest request, CancellationToken ct)
    {
        var result = await _auth.RegisterAdminAsync(request, User.Identity?.IsAuthenticated == true && User.IsInRole("Admin"), ct);
        return FromStatus(result, _auth);
    }

    [HttpPost]
    public async Task<ActionResult<AuthResultDto>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await _auth.LoginAsync(request, ct);
        return FromStatus(result, _auth);
    }

    [HttpPost]
    public async Task<ActionResult<AuthResultDto>> Refresh([FromBody] RefreshRequest request, CancellationToken ct)
    {
        var result = await _auth.RefreshAsync(request, ct);
        return FromStatus(result, _auth);
    }

    [HttpPost]
    public async Task<ActionResult<OtpResultDto>> SendOtp([FromBody] SendOtpRequest request, CancellationToken ct)
    {
        var result = await _auth.SendOtpAsync(request, ct);
        return FromStatus(result, _auth);
    }

    [HttpPost]
    public async Task<ActionResult<OtpResultDto>> VerifyOtp([FromBody] VerifyOtpRequest request, CancellationToken ct)
    {
        var result = await _auth.VerifyOtpAsync(request, ct);
        return FromStatus(result, _auth);
    }

    [HttpPost]
    public async Task<ActionResult<AuthResultDto>> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken ct)
    {
        var result = await _auth.ResetPasswordAsync(request, ct);
        return FromStatus(result, _auth);
    }
}

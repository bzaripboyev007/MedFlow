using System.Security.Cryptography;
using System.Text;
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
    private readonly IConfiguration _configuration;
    private readonly LoginThrottle _loginThrottle;

    public AuthController(IAuthService auth, IConfiguration configuration, LoginThrottle loginThrottle)
    {
        _auth = auth;
        _configuration = configuration;
        _loginThrottle = loginThrottle;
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
        var callerIsAdmin = User.Identity?.IsAuthenticated == true && User.IsInRole("Admin");
        var result = await _auth.RegisterAdminAsync(request, callerIsAdmin, IsSetupKeyValid(request.SetupKey), ct);
        return FromStatus(result, _auth);
    }

    [HttpPost]
    public async Task<ActionResult<AuthResultDto>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        // Bitta IP + raqam juftligi bo'yicha qisqa blok: begona odam boshqa IP dagi egasini bloklay olmaydi.
        var throttleKey = LoginThrottle.Key(request.PhoneNumber, HttpContext.Connection.RemoteIpAddress?.ToString());
        if (_loginThrottle.IsBlocked(throttleKey, out var minutesLeft))
        {
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { error = $"Juda ko'p noto'g'ri urinish. {minutesLeft} daqiqadan keyin qayta urinib ko'ring." });
        }

        var result = await _auth.LoginAsync(request, ct);
        if (_auth.IsValid)
        {
            _loginThrottle.Reset(throttleKey);
        }
        else
        {
            _loginThrottle.RegisterFailure(throttleKey);
        }

        return FromStatus(result, _auth);
    }

    /// <summary>Telegram Mini App ichidan kirish: frontend Telegram.WebApp.initData ni yuboradi.</summary>
    [HttpPost]
    public async Task<ActionResult<AuthResultDto>> TelegramLogin([FromBody] TelegramLoginRequest request, CancellationToken ct)
    {
        var result = await _auth.TelegramLoginAsync(request, ct);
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
    public async Task<IActionResult> Logout([FromBody] RefreshRequest request, CancellationToken ct)
    {
        await _auth.LogoutAsync(request.RefreshToken, ct);
        return NoContent();
    }

    [HttpPost]
    public async Task<ActionResult<AuthResultDto>> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken ct)
    {
        var result = await _auth.ResetPasswordAsync(request, ct);
        return FromStatus(result, _auth);
    }

    private bool IsSetupKeyValid(string? provided)
    {
        var expected = _configuration["Auth:AdminSetupKey"];
        if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrEmpty(provided))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(provided));
    }
}

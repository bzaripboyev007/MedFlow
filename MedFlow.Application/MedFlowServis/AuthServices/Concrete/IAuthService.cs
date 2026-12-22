using MedFlow.Application.MedFlowServis.OtpServices;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.AuthServices.Concrete;

public interface IAuthService : IStatusGeneric
{
    Task<AuthResultDto?> RegisterPatientAsync(RegisterPatientRequest request, CancellationToken ct = default);
    Task<AuthResultDto?> RegisterAdminAsync(RegisterAdminRequest request, bool callerIsAdmin, bool setupKeyValid, CancellationToken ct = default);
    Task<AuthResultDto?> LoginAsync(LoginRequest request, CancellationToken ct = default);
    /// <summary>Telegram Mini App ichidan initData orqali parolsiz kirish.</summary>
    Task<AuthResultDto?> TelegramLoginAsync(TelegramLoginRequest request, CancellationToken ct = default);
    Task<AuthResultDto?> RefreshAsync(RefreshRequest request, CancellationToken ct = default);
    Task<OtpResultDto?> SendOtpAsync(SendOtpRequest request, CancellationToken ct = default);
    Task<OtpResultDto?> VerifyOtpAsync(VerifyOtpRequest request, CancellationToken ct = default);
    Task<AuthResultDto?> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default);

    /// <summary>Refresh tokenni serverda bekor qiladi (chiqish).</summary>
    Task<bool> LogoutAsync(string? refreshToken, CancellationToken ct = default);
}

using System.ComponentModel.DataAnnotations;
using MedFlow.Application.Common;

namespace MedFlow.Application.MedFlowServis.AuthServices;

public class ResetPasswordRequest
{
    public string PhoneNumber { get; set; } = null!;
    [StrongPassword]
    public string NewPassword { get; set; } = null!;

    /// <summary>/Auth/VerifyOtp qaytargan bir martalik tasdiq tokeni.</summary>
    public string VerificationToken { get; set; } = null!;
}

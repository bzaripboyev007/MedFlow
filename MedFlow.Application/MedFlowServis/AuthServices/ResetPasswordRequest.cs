using System.ComponentModel.DataAnnotations;
using MedFlow.Application.Common;

namespace MedFlow.Application.MedFlowServis.AuthServices;

public class ResetPasswordRequest
{
    public string PhoneNumber { get; set; } = null!;
    [MinLength(AuthConstants.MinPasswordLength, ErrorMessage = "Parol kamida {1} belgidan iborat bo'lishi kerak.")]
    public string NewPassword { get; set; } = null!;
}

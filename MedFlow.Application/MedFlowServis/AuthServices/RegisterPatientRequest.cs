using System.ComponentModel.DataAnnotations;
using MedFlow.Application.Common;

namespace MedFlow.Application.MedFlowServis.AuthServices;

public class RegisterPatientRequest
{
    [StringLength(200, ErrorMessage = "Ism 200 belgidan oshmasligi kerak.")]
    public string FullName { get; set; } = null!;
    public DateTime BirthDate { get; set; }
    [StringLength(30, ErrorMessage = "Telefon 30 belgidan oshmasligi kerak.")]
    public string PhoneNumber { get; set; } = null!;
    [StrongPassword]
    public string Password { get; set; } = null!;
    public long? ParentId { get; set; }
    public bool IsChild { get; set; }
    [StringLength(1000, ErrorMessage = "Allergiya matni 1000 belgidan oshmasligi kerak.")]
    public string? Allergies { get; set; }

    /// <summary>/Auth/VerifyOtp qaytargan bir martalik tasdiq tokeni.</summary>
    [StringLength(200, ErrorMessage = "Token 200 belgidan oshmasligi kerak.")]
    public string VerificationToken { get; set; } = null!;
}

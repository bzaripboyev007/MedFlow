namespace MedFlow.Application.MedFlowServis.AuthServices;

public class OtpResultDto
{
    public bool Success { get; set; } = true;

    /// <summary>
    /// Faqat VerifyOtp javobida: bir martalik tasdiq tokeni. RegisterPatient / ResetPassword so'roviga
    /// shu qiymat yuborilishi shart.
    /// </summary>
    public string? VerificationToken { get; set; }
}

using System.ComponentModel.DataAnnotations;
using MedFlow.Application.Common;

namespace MedFlow.Application.MedFlowServis.AuthServices;

public class RegisterAdminRequest
{
    [StringLength(200, ErrorMessage = "Ism 200 belgidan oshmasligi kerak.")]
    public string FullName { get; set; } = null!;
    [StringLength(30, ErrorMessage = "Telefon 30 belgidan oshmasligi kerak.")]
    public string PhoneNumber { get; set; } = null!;
    [StrongPassword]
    public string Password { get; set; } = null!;

    /// <summary>
    /// Faqat birinchi adminni yaratishda: serverdagi "Auth:AdminSetupKey" sozlamasi bilan bir xil bo'lishi kerak.
    /// Admin allaqachon mavjud bo'lsa e'tiborga olinmaydi (yangi adminni faqat amaldagi admin yaratadi).
    /// </summary>
    [StringLength(200, ErrorMessage = "Kalit 200 belgidan oshmasligi kerak.")]
    public string? SetupKey { get; set; }
}

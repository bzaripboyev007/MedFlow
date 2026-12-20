using System.ComponentModel.DataAnnotations;
namespace MedFlow.Application.MedFlowServis.PatientServices;

public class UpdatePatientRequest
{
    [StringLength(200, ErrorMessage = "Ism 200 belgidan oshmasligi kerak.")]
    public string FullName { get; set; } = null!;
    [StringLength(30, ErrorMessage = "Telefon 30 belgidan oshmasligi kerak.")]
    public string Phone { get; set; } = null!;
    [StringLength(1000, ErrorMessage = "Allergiya matni 1000 belgidan oshmasligi kerak.")]
    public string? Allergies { get; set; }
}

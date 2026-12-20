using System.ComponentModel.DataAnnotations;
namespace MedFlow.Application.MedFlowServis.PatientServices;

public class CreatePatientRequest
{
    [StringLength(200, ErrorMessage = "Ism 200 belgidan oshmasligi kerak.")]
    public string FullName { get; set; } = null!;
    public DateTime BirthDate { get; set; }
    [StringLength(30, ErrorMessage = "Telefon 30 belgidan oshmasligi kerak.")]
    public string Phone { get; set; } = null!;
    public long? ParentId { get; set; }
    public bool IsChild { get; set; }
    [StringLength(1000, ErrorMessage = "Allergiya matni 1000 belgidan oshmasligi kerak.")]
    public string? Allergies { get; set; }
}

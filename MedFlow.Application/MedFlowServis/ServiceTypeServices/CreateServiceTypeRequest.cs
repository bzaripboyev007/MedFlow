using System.ComponentModel.DataAnnotations;
namespace MedFlow.Application.MedFlowServis.ServiceTypeServices;

public class CreateServiceTypeRequest
{
    [StringLength(200, ErrorMessage = "Nomi 200 belgidan oshmasligi kerak.")]
    public string Name { get; set; } = null!;
    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "Seans narxi 0 dan 100000000 gacha bo'lishi kerak.")]
    public decimal PricePerSession { get; set; }
}

using System.ComponentModel.DataAnnotations;
using MedFlow.Domain.Enums;
namespace MedFlow.Application.MedFlowServis.NurseServices;

public class UpdateNurseRequest
{
    [StringLength(200, ErrorMessage = "Ism 200 belgidan oshmasligi kerak.")]
    public string FullName { get; set; } = null!;
    [StringLength(30, ErrorMessage = "Telefon 30 belgidan oshmasligi kerak.")]
    public string Phone { get; set; } = null!;
    [StringLength(200, ErrorMessage = "Mutaxassislik 200 belgidan oshmasligi kerak.")]
    public string Specialization { get; set; } = null!;
    /// <summary>Berilmasa (null) - toifa o'zgarmaydi.</summary>
    [EnumDataType(typeof(NurseType), ErrorMessage = "Toifa noto'g'ri.")]
    public NurseType? Type { get; set; }
    /// <summary>Berilmasa (null) - jinsi o'zgarmaydi.</summary>
    [EnumDataType(typeof(Gender), ErrorMessage = "Jinsi noto'g'ri.")]
    public Gender? Gender { get; set; }
    public bool IsActive { get; set; }
    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "Tashrif narxi 0 dan 100000000 gacha bo'lishi kerak.")]
    public decimal PricePerVisit { get; set; }
}

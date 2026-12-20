using MedFlow.Domain.Enums;

using System.ComponentModel.DataAnnotations;
using MedFlow.Application.Common;

namespace MedFlow.Application.MedFlowServis.NurseServices;

public class CreateNurseRequest
{
    [StringLength(200, ErrorMessage = "Ism 200 belgidan oshmasligi kerak.")]
    public string FullName { get; set; } = null!;
    public NurseType Type { get; set; }
    public Gender? Gender { get; set; }
    [StringLength(30, ErrorMessage = "Telefon 30 belgidan oshmasligi kerak.")]
    public string Phone { get; set; } = null!;
    [StringLength(200, ErrorMessage = "Mutaxassislik 200 belgidan oshmasligi kerak.")]
    public string Specialization { get; set; } = null!;
    public DateTime ExperienceStartDate { get; set; }

    /// <summary>Hamshira panelga telefon raqami orqali kiradi — alohida "Login" maydoni ishlatilmaydi (X-17).</summary>
    [StrongPassword]
    public string Password { get; set; } = null!;

    /// <summary>Bitta tashrif narxi. 0 bo'lsa standart narx qo'yiladi.</summary>
    [Range(typeof(decimal), "0", "100000000", ErrorMessage = "Tashrif narxi 0 dan 100000000 gacha bo'lishi kerak.")]
    public decimal PricePerVisit { get; set; }
}

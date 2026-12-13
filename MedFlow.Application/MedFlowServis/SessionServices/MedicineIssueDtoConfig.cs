using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.SessionServices;

/// <summary>MedicineIssueDto uchun mapping sozlamasi. ForMember'da yozilmagan maydonlar nomi bo'yicha avtomatik.</summary>
public class MedicineIssueDtoConfig : PerDtoConfig<MedicineIssueDto, MedicineIssue>
{
    public override Action<IMappingExpression<MedicineIssue, MedicineIssueDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.MedicineName, x => x.MapFrom(ent => ent.Medicine != null ? ent.Medicine.Name : ""))
        ;
}

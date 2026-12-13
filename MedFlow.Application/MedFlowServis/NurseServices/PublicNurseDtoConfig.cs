using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.NurseServices;

/// <summary>PublicNurseDto uchun mapping sozlamasi. Qolgan maydonlar nomi bo'yicha avtomatik.</summary>
public class PublicNurseDtoConfig : PerDtoConfig<PublicNurseDto, Nurse>
{
    public override Action<IMappingExpression<Nurse, PublicNurseDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.ExperienceYears, x => x.MapFrom(ent => NurseDtoConfig.ExperienceYearsFrom(ent.ExperienceStartDate)))
        ;
}

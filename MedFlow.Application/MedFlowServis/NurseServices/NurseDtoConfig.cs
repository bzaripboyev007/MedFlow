using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.NurseServices;

/// <summary>NurseDto uchun mapping sozlamasi. Qolgan maydonlar nomi bo'yicha avtomatik.</summary>
public class NurseDtoConfig : PerDtoConfig<NurseDto, Nurse>
{
    public override Action<IMappingExpression<Nurse, NurseDto>> AlterReadMapping =>
        cfg => cfg
            // SQL'dan keyin EF bu metodni xotirada chaqiradi (oxirgi Select'da ruxsat etilgan).
            .ForMember(x => x.ExperienceYears, x => x.MapFrom(ent => ExperienceYearsFrom(ent.ExperienceStartDate)))
            .ForMember(x => x.CompletedCoursesCount, x => x.Ignore())
        ;

    /// <summary>Ish stajining to'liq yillari (PublicNurseDtoConfig ham ishlatadi).</summary>
    public static int ExperienceYearsFrom(DateTime experienceStartDate)
        => (int)((DateTime.Today - experienceStartDate).TotalDays / 365.25);
}

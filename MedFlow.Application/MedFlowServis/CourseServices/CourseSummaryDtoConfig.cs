using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.CourseServices;

/// <summary>CourseSummaryDto uchun mapping sozlamasi. Qolgan maydonlar nomi bo'yicha avtomatik.</summary>
public class CourseSummaryDtoConfig : PerDtoConfig<CourseSummaryDto, TreatmentCourse>
{
    public override Action<IMappingExpression<TreatmentCourse, CourseSummaryDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.PatientName, x => x.MapFrom(ent => ent.Patient != null ? ent.Patient.FullName : ""))
            .ForMember(x => x.PrimaryNurseName, x => x.MapFrom(ent => ent.PrimaryNurse != null ? ent.PrimaryNurse.FullName : ""))
        ;
}

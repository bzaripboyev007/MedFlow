using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.PatientServices;

/// <summary>PatientDto uchun mapping sozlamasi. Qolgan maydonlar nomi bo'yicha avtomatik.</summary>
public class PatientDtoConfig : PerDtoConfig<PatientDto, Patient>
{
    public override Action<IMappingExpression<Patient, PatientDto>> AlterReadMapping =>
        cfg => cfg
            // Ikkalasini ham PatientService tashriflar bo'yicha alohida to'ldiradi.
            .ForMember(x => x.LastVisitDate, x => x.Ignore())
            .ForMember(x => x.TreatmentStartedAt, x => x.Ignore())
        ;
}

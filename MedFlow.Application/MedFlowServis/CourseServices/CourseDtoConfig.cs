using MedFlow.Application.Common.Mapping;
using MedFlow.Application.MedFlowServis.SessionServices;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.CourseServices;

/// <summary>
/// CourseDto uchun mapping sozlamasi. Faqat modelda nomi boshqacha bo'lgan maydonlar yoziladi,
/// qolganlari nomi bo'yicha avtomatik (ServiceTypeName -> ServiceType.Name ham avtomatik).
/// </summary>
public class CourseDtoConfig : PerDtoConfig<CourseDto, TreatmentCourse>
{
    public override Action<IMappingExpression<TreatmentCourse, CourseDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.PatientName, x => x.MapFrom(ent => ent.Patient != null ? ent.Patient.FullName : ""))
            .ForMember(x => x.PrimaryNurseName, x => x.MapFrom(ent => ent.PrimaryNurse != null ? ent.PrimaryNurse.FullName : ""))
            // Kurs ochilgan paytdagi narx (snapshot); eski kurslarda - xizmatning joriy narxi
            .ForMember(x => x.PricePerSession, x => x.MapFrom(ent => ent.PricePerSession ?? (ent.ServiceType != null ? ent.ServiceType.PricePerSession : 0m)))
            .ForMember(x => x.ProgressText, x => x.MapFrom(ent => ent.CompletedSessions + "/" + ent.TotalSessions + " muolaja bajarildi"))
            // Seans maydonlari SessionDtoConfig bilan bir xil, faqat PatientId kursdan olinadi.
            .ForMember(x => x.Sessions, x => x.MapFrom(ent => ent.Sessions
                .OrderBy(s => s.SeqNo)
                .Select(s => new SessionDto
                {
                    Id = s.Id,
                    CourseId = s.CourseId,
                    SeqNo = s.SeqNo,
                    ScheduledAt = s.ScheduledAt,
                    ActualStartAt = s.ActualStartAt,
                    ActualEndAt = s.ActualEndAt,
                    NurseId = s.NurseId,
                    NurseName = s.Nurse != null ? s.Nurse.FullName : "",
                    PatientId = ent.PatientId,
                    Status = s.Status,
                    Notes = s.Notes
                })
                .ToList()))
        ;
}

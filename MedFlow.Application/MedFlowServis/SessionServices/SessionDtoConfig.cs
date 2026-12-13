using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.SessionServices;

/// <summary>
/// SessionDto uchun mapping sozlamasi. Qolgan maydonlar nomi bo'yicha avtomatik.
/// CourseDtoConfig ichida seanslar uchun xuddi shu qoidalar yozilgan - o'zgartirsangiz ikkalasini ham yangilang.
/// </summary>
public class SessionDtoConfig : PerDtoConfig<SessionDto, Session>
{
    public override Action<IMappingExpression<Session, SessionDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.NurseName, x => x.MapFrom(ent => ent.Nurse != null ? ent.Nurse.FullName : ""))
            .ForMember(x => x.PatientId, x => x.MapFrom(ent => ent.Course != null ? ent.Course.PatientId : 0))
        ;
}

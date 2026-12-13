using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.ServiceTypeServices;

/// <summary>
/// ServiceTypeDto uchun mapping sozlamasi. Hozir hamma maydon nomi bo'yicha modeldan olinadi, shuning uchun
/// AlterReadMapping yozilmagan. Nomi boshqacha maydon qo'shilsa, shu yerga yozing:
/// <code>
/// public override Action&lt;IMappingExpression&lt;ServiceType, ServiceTypeDto&gt;&gt; AlterReadMapping =>
///     cfg => cfg
///         .ForMember(x => x.Maydon, x => x.MapFrom(ent => ...));
/// </code>
/// </summary>
public class ServiceTypeDtoConfig : PerDtoConfig<ServiceTypeDto, ServiceType>
{
}

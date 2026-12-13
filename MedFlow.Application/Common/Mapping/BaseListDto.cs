using MedFlow.Domain.Common;

namespace MedFlow.Application.Common.Mapping;

/// <summary>Ro'yxat DTO'lari uchun umumiy asos - Id shu yerda (Uzasbo2'dagi ErpListDto kabi).</summary>
public abstract class BaseListDto<TId> : IHaveIdProp<TId>
{
    public TId Id { get; set; } = default!;
}

/// <summary>Holati ADM.ENUM_STATUS spravochnigiga bog'langan yozuvlar.</summary>
public interface IHaveStatusId
{
    int StatusId { get; set; }
}

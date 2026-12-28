using MedFlow.Application.Common;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>
/// GetListBronDto uchun mapping sozlamasi (Uzasbo2'dagi Forma1ListDtoConfig kabi).
/// Qolgan maydonlar (Id, FullName, BookingDate, BookingTime, TotalPrice, ServiceType, StatusId) nomi bo'yicha avtomatik.
/// </summary>
public class GetListBronDtoConfig : PerDtoConfig<GetListBronDto, Booking>
{
    public override Action<IMappingExpression<Booking, GetListBronDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.NurseName, x => x.MapFrom(ent => ent.Nurse != null ? ent.Nurse.FullName : ""))
            .ForMember(x => x.Status, x => x.MapFrom(ent =>
                ent.StatusId == StatusIdConst.CREATED && ent.NurseConfirmedAt != null ? StatusIdConst.NurseConfirmedName
                : ent.Status != null ? ent.Status.NameUz : ""))
        ;
}

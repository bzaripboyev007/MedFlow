using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.BookingServices;

/// <summary>
/// BookingDto uchun mapping sozlamasi (Uzasbo2'dagi Forma1DtoConfig kabi).
/// Bu yerda faqat modelda nomi boshqacha bo'lgan maydonlar yoziladi, qolganlari nomi bo'yicha avtomatik.
/// </summary>
public class BookingDtoConfig : PerDtoConfig<BookingDto, Booking>
{
    public override Action<IMappingExpression<Booking, BookingDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.NurseName, x => x.MapFrom(ent => ent.Nurse != null ? ent.Nurse.FullName : ""))
            .ForMember(x => x.Status, x => x.MapFrom(ent => ent.Status != null ? ent.Status.NameUz : ""))
        ;
}

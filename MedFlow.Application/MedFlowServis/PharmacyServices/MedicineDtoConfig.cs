using MedFlow.Application.Common;
using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.PharmacyServices;

/// <summary>MedicineDto uchun mapping sozlamasi. Qolgan maydonlar nomi bo'yicha avtomatik.</summary>
public class MedicineDtoConfig : PerDtoConfig<MedicineDto, Medicine>
{
    public override Action<IMappingExpression<Medicine, MedicineDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.IsLowStock, x => x.MapFrom(ent => ent.StockQty <= ent.MinStockLevel))
            .ForMember(x => x.IsExpiringSoon, x => x.MapFrom(ent => ent.ExpiryDate <= ExpirySoonThreshold))
        ;

    /// <summary>
    /// Shu sanagacha muddati tugaydigan dori "tez orada tugaydi" hisoblanadi. Xususiyat sifatida
    /// yozilgan: EF uni har so'rovda xotirada hisoblab, SQL'ga parametr qilib beradi.
    /// </summary>
    public static DateTime ExpirySoonThreshold => DateTime.UtcNow.Date.AddDays(SchedulingConstants.ExpirySoonThresholdDays);
}

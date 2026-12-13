using MedFlow.Application.Common.Mapping;
using MedFlow.Domain.Entities;

namespace MedFlow.Application.MedFlowServis.WalletServices;

/// <summary>WalletEntryDto uchun mapping sozlamasi. ForMember'da yozilmagan maydonlar nomi bo'yicha avtomatik.</summary>
public class WalletEntryDtoConfig : PerDtoConfig<WalletEntryDto, PatientMedicineWallet>
{
    public override Action<IMappingExpression<PatientMedicineWallet, WalletEntryDto>> AlterReadMapping =>
        cfg => cfg
            .ForMember(x => x.MedicineName, x => x.MapFrom(ent => ent.Medicine != null ? ent.Medicine.Name : ""))
        ;
}

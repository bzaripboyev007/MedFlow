using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class EnumStatusConfiguration : IEntityTypeConfiguration<EnumStatus>
{
    public void Configure(EntityTypeBuilder<EnumStatus> builder)
    {
        builder.HasIndex(s => s.Code).IsUnique();

        // Spravochnik qiymatlari migratsiya bilan bazaga yoziladi.
        // ID'lar MedFlow.Application.Common.StatusIdConst bilan bir xil bo'lishi shart.
        builder.HasData(
            new EnumStatus { Id = 1, Code = "CREATED", NameRu = "Создан", NameUzCyrl = "Яратилган", NameUz = "Yangi", NameEn = "Created" },
            new EnumStatus { Id = 2, Code = "ACCEPTED", NameRu = "Принят", NameUzCyrl = "Келган", NameUz = "Kelgan", NameEn = "Accepted" },
            new EnumStatus { Id = 5, Code = "DELETED", NameRu = "Удален", NameUzCyrl = "Ўчирилган", NameUz = "O'chirildi", NameEn = "Deleted" },
            new EnumStatus { Id = 6, Code = "EXECUTING", NameRu = "Выполняется", NameUzCyrl = "Жараёнда", NameUz = "Jarayonda", NameEn = "Executing" },
            new EnumStatus { Id = 21, Code = "CANCELED", NameRu = "Отменено", NameUzCyrl = "Бекор қилинди", NameUz = "Bekor qilindi", NameEn = "Canceled" },
            new EnumStatus { Id = 22, Code = "FINISHED", NameRu = "Завершён", NameUzCyrl = "Якунланди", NameUz = "Yakunlandi", NameEn = "Finished" });
    }
}

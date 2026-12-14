using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class MedicineConfiguration : IEntityTypeConfiguration<Medicine>
{
    public void Configure(EntityTypeBuilder<Medicine> builder)
    {
        // Oxirgi himoya - kod xato qilsa ham ombor qoldig'i manfiy bo'lmaydi
        builder.ToTable(t => t.HasCheckConstraint("ck_medicines_stock_nonneg", "\"STOCK_QTY\" >= 0"));
    }
}

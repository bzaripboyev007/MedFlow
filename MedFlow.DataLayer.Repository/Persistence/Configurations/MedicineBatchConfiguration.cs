using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class MedicineBatchConfiguration : IEntityTypeConfiguration<MedicineBatch>
{
    public void Configure(EntityTypeBuilder<MedicineBatch> builder)
    {
        builder.HasOne(b => b.Medicine)
            .WithMany()
            .HasForeignKey(b => b.MedicineId)
            .OnDelete(DeleteBehavior.Restrict);

        // FEFO tanlovi: dori bo'yicha, muddat tartibida
        builder.HasIndex(b => new { b.MedicineId, b.ExpiryDate });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_medicine_batches_remaining_nonneg", "\"REMAINING_QTY\" >= 0");
            t.HasCheckConstraint("ck_medicine_batches_received_pos", "\"RECEIVED_QTY\" > 0");
        });
    }
}

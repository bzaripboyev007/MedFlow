using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class PatientMedicineWalletConfiguration : IEntityTypeConfiguration<PatientMedicineWallet>
{
    public void Configure(EntityTypeBuilder<PatientMedicineWallet> builder)
    {
        builder.HasOne(w => w.Patient)
            .WithMany(p => p.WalletEntries)
            .HasForeignKey(w => w.PatientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(w => w.Medicine)
            .WithMany(m => m.WalletEntries)
            .HasForeignKey(w => w.MedicineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(w => new { w.PatientId, w.MedicineId });

        // Qoldiq hal qilingan kurs - kurs o'chirilmaydi (Restrict), faqat to'lov hisobi uchun
        builder.HasOne(w => w.SettledCourse)
            .WithMany()
            .HasForeignKey(w => w.SettledCourseId)
            .OnDelete(DeleteBehavior.Restrict);

        // Oxirgi himoya - kod xato qilsa ham shkaf qoldig'i manfiy bo'lmaydi
        builder.ToTable(t => t.HasCheckConstraint("ck_wallet_remaining_nonneg", "\"REMAINING_QTY\" >= 0"));
    }
}

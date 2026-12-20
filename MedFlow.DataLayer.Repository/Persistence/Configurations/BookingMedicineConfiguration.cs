using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class BookingMedicineConfiguration : IEntityTypeConfiguration<BookingMedicine>
{
    public void Configure(EntityTypeBuilder<BookingMedicine> builder)
    {
        builder.HasOne(x => x.Booking)
            .WithMany(b => b.Medicines)
            .HasForeignKey(x => x.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Medicine)
            .WithMany()
            .HasForeignKey(x => x.MedicineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Nurse)
            .WithMany()
            .HasForeignKey(x => x.NurseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.BookingId);
        builder.HasIndex(x => x.IssuedAt);

        builder.ToTable(t => t.HasCheckConstraint("ck_booking_medicines_qty_pos", "\"QUANTITY\" > 0"));
    }
}

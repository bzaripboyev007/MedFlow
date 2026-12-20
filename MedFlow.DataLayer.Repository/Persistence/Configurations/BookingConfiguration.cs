using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.HasOne(b => b.Nurse)
            .WithMany()
            .HasForeignKey(b => b.NurseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(b => b.Status)
            .WithMany()
            .HasForeignKey(b => b.StatusId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Patient>()
            .WithMany()
            .HasForeignKey(b => b.PatientId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<TreatmentCourse>()
            .WithMany()
            .HasForeignKey(b => b.ConvertedCourseId)
            .OnDelete(DeleteBehavior.SetNull);

        // Bitta bron faqat bitta kursga aylanadi va bitta kurs bitta bronga bog'lanadi.
        builder.HasIndex(b => b.ConvertedCourseId)
            .IsUnique()
            .HasFilter("\"CONVERTED_COURSE_ID\" IS NOT NULL");

        builder.HasIndex(b => b.CreatedAt);
        builder.HasIndex(b => new { b.NurseId, b.BookingDate });
        // "Mening bronlarim", allergiya qidiruvi, bitta raqamdagi ochiq bronlar soni
        builder.HasIndex(b => b.Phone);
        // Dashboard, tushum va hisobotlar: kun + holat bo'yicha
        builder.HasIndex(b => new { b.BookingDate, b.StatusId });
    }
}

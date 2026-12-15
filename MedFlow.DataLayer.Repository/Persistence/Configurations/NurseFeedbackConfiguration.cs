using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class NurseFeedbackConfiguration : IEntityTypeConfiguration<NurseFeedback>
{
    public void Configure(EntityTypeBuilder<NurseFeedback> builder)
    {
        builder.HasOne(f => f.Nurse)
            .WithMany()
            .HasForeignKey(f => f.NurseId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(f => f.Booking)
            .WithMany()
            .HasForeignKey(f => f.BookingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(f => f.Course)
            .WithMany()
            .HasForeignKey(f => f.CourseId)
            .OnDelete(DeleteBehavior.Cascade);

        // Bitta bron/kursga bitta baho
        builder.HasIndex(f => f.BookingId).IsUnique().HasFilter("\"BOOKING_ID\" IS NOT NULL");
        builder.HasIndex(f => f.CourseId).IsUnique().HasFilter("\"COURSE_ID\" IS NOT NULL");
        builder.HasIndex(f => new { f.NurseId, f.Id });

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_nurse_feedback_score", "\"SCORE\" BETWEEN 1 AND 5");
            t.HasCheckConstraint("ck_nurse_feedback_target", "num_nonnulls(\"BOOKING_ID\", \"COURSE_ID\") = 1");
        });
    }
}

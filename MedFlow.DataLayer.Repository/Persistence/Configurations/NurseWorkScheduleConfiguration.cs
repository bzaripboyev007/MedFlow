using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class NurseWorkScheduleConfiguration : IEntityTypeConfiguration<NurseWorkSchedule>
{
    public void Configure(EntityTypeBuilder<NurseWorkSchedule> builder)
    {
        builder.HasOne(w => w.Nurse)
            .WithMany()
            .HasForeignKey(w => w.NurseId)
            .OnDelete(DeleteBehavior.Cascade);

        // Bir hamshiraga bir kunda bitta oraliq
        builder.HasIndex(w => new { w.NurseId, w.DayOfWeek }).IsUnique();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_nurse_schedule_day", "\"DAY_OF_WEEK\" BETWEEN 1 AND 7");
            t.HasCheckConstraint("ck_nurse_schedule_range", "\"START_MINUTES\" >= 0 AND \"END_MINUTES\" <= 1440 AND \"START_MINUTES\" < \"END_MINUTES\"");
        });
    }
}

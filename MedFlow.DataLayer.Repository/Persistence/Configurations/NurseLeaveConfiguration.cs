using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class NurseLeaveConfiguration : IEntityTypeConfiguration<NurseLeave>
{
    public void Configure(EntityTypeBuilder<NurseLeave> builder)
    {
        builder.HasOne(l => l.Nurse)
            .WithMany()
            .HasForeignKey(l => l.NurseId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(l => new { l.NurseId, l.FromDate, l.ToDate });

        builder.ToTable(t => t.HasCheckConstraint("ck_nurse_leave_range", "\"FROM_DATE\" <= \"TO_DATE\""));
    }
}

using MedFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedFlow.DataLayer.Repository.Persistence.Configurations;

public class BookingPaymentConfiguration : IEntityTypeConfiguration<BookingPayment>
{
    public void Configure(EntityTypeBuilder<BookingPayment> builder)
    {
        // Pul yozuvi bron bilan birga yo'qolmasligi kerak (bron baribir soft-delete qilinadi)
        builder.HasOne(p => p.Booking)
            .WithMany()
            .HasForeignKey(p => p.BookingId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.ReceivedBy)
            .WithMany()
            .HasForeignKey(p => p.ReceivedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(p => p.BookingId);
        builder.HasIndex(p => p.ReceivedAt);

        builder.ToTable(t => t.HasCheckConstraint("ck_booking_payments_amount_pos", "\"AMOUNT\" > 0"));
    }
}

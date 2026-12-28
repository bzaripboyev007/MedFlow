using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BookingReceiptDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RECEIPT_SENT_TO_ADMIN",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RECEIPT_SENT_TO_NURSE",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RECEIPT_SENT_TO_PATIENT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "boolean",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RECEIPT_SENT_TO_ADMIN",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "RECEIPT_SENT_TO_NURSE",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "RECEIPT_SENT_TO_PATIENT",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

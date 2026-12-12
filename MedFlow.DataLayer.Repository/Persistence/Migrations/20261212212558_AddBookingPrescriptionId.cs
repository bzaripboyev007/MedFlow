using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingPrescriptionId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PRESCRIPTION_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "bigint",
                precision: 19,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BOOKINGS_PRESCRIPTION_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "PRESCRIPTION_ID");

            migrationBuilder.AddForeignKey(
                name: "FK_BOOKINGS_PRESCRIPTIONS_PRESCRIPTION_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "PRESCRIPTION_ID",
                principalSchema: "CLINIC",
                principalTable: "PRESCRIPTIONS",
                principalColumn: "ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BOOKINGS_PRESCRIPTIONS_PRESCRIPTION_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropIndex(
                name: "IX_BOOKINGS_PRESCRIPTION_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "PRESCRIPTION_ID",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

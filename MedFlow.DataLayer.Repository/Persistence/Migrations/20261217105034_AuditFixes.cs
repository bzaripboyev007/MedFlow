using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "HOME_VISIT_FEE",
                schema: "CLINIC",
                table: "TREATMENT_COURSES",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "POSTPONE_COUNT",
                schema: "CLINIC",
                table: "TREATMENT_COURSES",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "PRICE_PER_SESSION",
                schema: "CLINIC",
                table: "TREATMENT_COURSES",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HOME_VISIT_FEE",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TREATMENT_COURSES_STATUS",
                schema: "CLINIC",
                table: "TREATMENT_COURSES",
                column: "STATUS");

            migrationBuilder.CreateIndex(
                name: "IX_SESSIONS_STATUS_SCHEDULED_AT",
                schema: "CLINIC",
                table: "SESSIONS",
                columns: new[] { "STATUS", "SCHEDULED_AT" });

            migrationBuilder.CreateIndex(
                name: "IX_PAYMENTS_PAID_AT",
                schema: "PAYMENT",
                table: "PAYMENTS",
                column: "PAID_AT");

            migrationBuilder.CreateIndex(
                name: "IX_MEDICINE_ISSUES_ISSUED_AT",
                schema: "PHARMACY",
                table: "MEDICINE_ISSUES",
                column: "ISSUED_AT");

            migrationBuilder.CreateIndex(
                name: "IX_BOOKINGS_BOOKING_DATE_STATUS_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                columns: new[] { "BOOKING_DATE", "STATUS_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_BOOKINGS_PHONE",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "PHONE");

            migrationBuilder.CreateIndex(
                name: "IX_BOOKING_MEDICINES_ISSUED_AT",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES",
                column: "ISSUED_AT");

            // Dori nomi katta-kichik harfdan qat'i nazar noyob: parallel ikki so'rov bir xil dorini
            // ikki marta yarata olmasin (servisdagi tekshiruv bunga yetarli emas edi).
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX \"UX_MEDICINES_NAME_LOWER\" ON \"PHARMACY\".\"MEDICINES\" (lower(btrim(\"NAME\")));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"PHARMACY\".\"UX_MEDICINES_NAME_LOWER\";");

            migrationBuilder.DropIndex(
                name: "IX_TREATMENT_COURSES_STATUS",
                schema: "CLINIC",
                table: "TREATMENT_COURSES");

            migrationBuilder.DropIndex(
                name: "IX_SESSIONS_STATUS_SCHEDULED_AT",
                schema: "CLINIC",
                table: "SESSIONS");

            migrationBuilder.DropIndex(
                name: "IX_PAYMENTS_PAID_AT",
                schema: "PAYMENT",
                table: "PAYMENTS");

            migrationBuilder.DropIndex(
                name: "IX_MEDICINE_ISSUES_ISSUED_AT",
                schema: "PHARMACY",
                table: "MEDICINE_ISSUES");

            migrationBuilder.DropIndex(
                name: "IX_BOOKINGS_BOOKING_DATE_STATUS_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropIndex(
                name: "IX_BOOKINGS_PHONE",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropIndex(
                name: "IX_BOOKING_MEDICINES_ISSUED_AT",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES");

            migrationBuilder.DropColumn(
                name: "HOME_VISIT_FEE",
                schema: "CLINIC",
                table: "TREATMENT_COURSES");

            migrationBuilder.DropColumn(
                name: "POSTPONE_COUNT",
                schema: "CLINIC",
                table: "TREATMENT_COURSES");

            migrationBuilder.DropColumn(
                name: "PRICE_PER_SESSION",
                schema: "CLINIC",
                table: "TREATMENT_COURSES");

            migrationBuilder.DropColumn(
                name: "HOME_VISIT_FEE",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

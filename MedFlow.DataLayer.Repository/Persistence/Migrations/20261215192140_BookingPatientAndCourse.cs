using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BookingPatientAndCourse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CONVERTED_COURSE_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "bigint",
                precision: 19,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PATIENT_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "bigint",
                precision: 19,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BOOKINGS_CONVERTED_COURSE_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "CONVERTED_COURSE_ID",
                unique: true,
                filter: "\"CONVERTED_COURSE_ID\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BOOKINGS_PATIENT_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "PATIENT_ID");

            migrationBuilder.AddForeignKey(
                name: "FK_BOOKINGS_PATIENTS_PATIENT_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "PATIENT_ID",
                principalSchema: "ADM",
                principalTable: "PATIENTS",
                principalColumn: "ID",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_BOOKINGS_TREATMENT_COURSES_CONVERTED_COURSE_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "CONVERTED_COURSE_ID",
                principalSchema: "CLINIC",
                principalTable: "TREATMENT_COURSES",
                principalColumn: "ID",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BOOKINGS_PATIENTS_PATIENT_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropForeignKey(
                name: "FK_BOOKINGS_TREATMENT_COURSES_CONVERTED_COURSE_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropIndex(
                name: "IX_BOOKINGS_CONVERTED_COURSE_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropIndex(
                name: "IX_BOOKINGS_PATIENT_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "CONVERTED_COURSE_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "PATIENT_ID",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

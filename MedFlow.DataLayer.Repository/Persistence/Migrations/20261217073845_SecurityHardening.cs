using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SecurityHardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // xmin - PostgreSQL tizim ustuni (har jadvalda bor): TreatmentCourse/Session uchun faqat
            // modelda concurrency token sifatida ishlatiladi, bazaga ustun qo'shilmaydi.
            migrationBuilder.AddColumn<string>(
                name: "SECURITY_STAMP",
                schema: "IDM",
                table: "USERS",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UNIT_PRICE",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "CODE",
                schema: "IDM",
                table: "OTP_CODES",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SECURITY_STAMP",
                schema: "IDM",
                table: "USERS");

            migrationBuilder.DropColumn(
                name: "UNIT_PRICE",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.AlterColumn<string>(
                name: "CODE",
                schema: "IDM",
                table: "OTP_CODES",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(64)",
                oldMaxLength: 64,
                oldNullable: true);
        }
    }
}

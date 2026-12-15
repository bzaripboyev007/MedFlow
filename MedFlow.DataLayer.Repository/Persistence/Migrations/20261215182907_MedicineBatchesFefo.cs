using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MedicineBatchesFefo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "BATCH_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                type: "bigint",
                precision: 19,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BATCH_ID",
                schema: "PHARMACY",
                table: "MEDICINE_ISSUES",
                type: "bigint",
                precision: 19,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BATCH_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES",
                type: "bigint",
                precision: 19,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MEDICINE_BATCHES",
                schema: "PHARMACY",
                columns: table => new
                {
                    ID = table.Column<long>(type: "bigint", precision: 19, nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MEDICINE_ID = table.Column<int>(type: "integer", precision: 10, nullable: false),
                    BATCH_NO = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    EXPIRY_DATE = table.Column<DateTime>(type: "date", nullable: false),
                    RECEIVED_QTY = table.Column<int>(type: "integer", nullable: false),
                    REMAINING_QTY = table.Column<int>(type: "integer", nullable: false),
                    PURCHASE_PRICE = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RECEIVED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    WRITTEN_OFF_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    WRITTEN_OFF_QTY = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MEDICINE_BATCHES", x => x.ID);
                    table.CheckConstraint("ck_medicine_batches_received_pos", "\"RECEIVED_QTY\" > 0");
                    table.CheckConstraint("ck_medicine_batches_remaining_nonneg", "\"REMAINING_QTY\" >= 0");
                    table.ForeignKey(
                        name: "FK_MEDICINE_BATCHES_MEDICINES_MEDICINE_ID",
                        column: x => x.MEDICINE_ID,
                        principalSchema: "PHARMACY",
                        principalTable: "MEDICINES",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PATIENT_MEDICINE_WALLETS_BATCH_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                column: "BATCH_ID");

            migrationBuilder.CreateIndex(
                name: "IX_MEDICINE_ISSUES_BATCH_ID",
                schema: "PHARMACY",
                table: "MEDICINE_ISSUES",
                column: "BATCH_ID");

            migrationBuilder.CreateIndex(
                name: "IX_BOOKING_MEDICINES_BATCH_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES",
                column: "BATCH_ID");

            migrationBuilder.CreateIndex(
                name: "IX_MEDICINE_BATCHES_MEDICINE_ID_EXPIRY_DATE",
                schema: "PHARMACY",
                table: "MEDICINE_BATCHES",
                columns: new[] { "MEDICINE_ID", "EXPIRY_DATE" });

            migrationBuilder.AddForeignKey(
                name: "FK_BOOKING_MEDICINES_MEDICINE_BATCHES_BATCH_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES",
                column: "BATCH_ID",
                principalSchema: "PHARMACY",
                principalTable: "MEDICINE_BATCHES",
                principalColumn: "ID");

            migrationBuilder.AddForeignKey(
                name: "FK_MEDICINE_ISSUES_MEDICINE_BATCHES_BATCH_ID",
                schema: "PHARMACY",
                table: "MEDICINE_ISSUES",
                column: "BATCH_ID",
                principalSchema: "PHARMACY",
                principalTable: "MEDICINE_BATCHES",
                principalColumn: "ID");

            migrationBuilder.AddForeignKey(
                name: "FK_PATIENT_MEDICINE_WALLETS_MEDICINE_BATCHES_BATCH_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                column: "BATCH_ID",
                principalSchema: "PHARMACY",
                principalTable: "MEDICINE_BATCHES",
                principalColumn: "ID");

            // Mavjud qoldiq -> har dori uchun birinchi partiya (muddati dori kartasidagi muddat).
            // Aks holda partiyalar bo'sh qolib, omborda turgan dorini berib bo'lmasdi.
            migrationBuilder.Sql(@"
INSERT INTO ""PHARMACY"".""MEDICINE_BATCHES""
    (""MEDICINE_ID"", ""BATCH_NO"", ""EXPIRY_DATE"", ""RECEIVED_QTY"", ""REMAINING_QTY"", ""PURCHASE_PRICE"", ""RECEIVED_AT"", ""WRITTEN_OFF_QTY"")
SELECT ""ID"", 'BOSHLANGICH', ""EXPIRY_DATE"", ""STOCK_QTY"", ""STOCK_QTY"", 0, now(), 0
FROM ""PHARMACY"".""MEDICINES""
WHERE ""STOCK_QTY"" > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BOOKING_MEDICINES_MEDICINE_BATCHES_BATCH_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES");

            migrationBuilder.DropForeignKey(
                name: "FK_MEDICINE_ISSUES_MEDICINE_BATCHES_BATCH_ID",
                schema: "PHARMACY",
                table: "MEDICINE_ISSUES");

            migrationBuilder.DropForeignKey(
                name: "FK_PATIENT_MEDICINE_WALLETS_MEDICINE_BATCHES_BATCH_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropTable(
                name: "MEDICINE_BATCHES",
                schema: "PHARMACY");

            migrationBuilder.DropIndex(
                name: "IX_PATIENT_MEDICINE_WALLETS_BATCH_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropIndex(
                name: "IX_MEDICINE_ISSUES_BATCH_ID",
                schema: "PHARMACY",
                table: "MEDICINE_ISSUES");

            migrationBuilder.DropIndex(
                name: "IX_BOOKING_MEDICINES_BATCH_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES");

            migrationBuilder.DropColumn(
                name: "BATCH_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropColumn(
                name: "BATCH_ID",
                schema: "PHARMACY",
                table: "MEDICINE_ISSUES");

            migrationBuilder.DropColumn(
                name: "BATCH_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES");
        }
    }
}

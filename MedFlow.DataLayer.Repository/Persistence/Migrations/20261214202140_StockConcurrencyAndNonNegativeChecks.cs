using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StockConcurrencyAndNonNegativeChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "PHARMACY",
                table: "MEDICINES",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddCheckConstraint(
                name: "ck_wallet_remaining_nonneg",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                sql: "\"REMAINING_QTY\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_medicines_stock_nonneg",
                schema: "PHARMACY",
                table: "MEDICINES",
                sql: "\"STOCK_QTY\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_wallet_remaining_nonneg",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropCheckConstraint(
                name: "ck_medicines_stock_nonneg",
                schema: "PHARMACY",
                table: "MEDICINES");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "PHARMACY",
                table: "MEDICINES");
        }
    }
}

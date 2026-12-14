using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WalletLeftoverSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SETTLED_AT",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SETTLED_COURSE_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                type: "bigint",
                precision: 19,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SETTLED_QTY",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "SETTLED_UNIT_PRICE",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SETTLE_ACTION",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PATIENT_MEDICINE_WALLETS_SETTLED_COURSE_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                column: "SETTLED_COURSE_ID");

            migrationBuilder.AddForeignKey(
                name: "FK_PATIENT_MEDICINE_WALLETS_TREATMENT_COURSES_SETTLED_COURSE_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS",
                column: "SETTLED_COURSE_ID",
                principalSchema: "CLINIC",
                principalTable: "TREATMENT_COURSES",
                principalColumn: "ID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PATIENT_MEDICINE_WALLETS_TREATMENT_COURSES_SETTLED_COURSE_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropIndex(
                name: "IX_PATIENT_MEDICINE_WALLETS_SETTLED_COURSE_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropColumn(
                name: "SETTLED_AT",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropColumn(
                name: "SETTLED_COURSE_ID",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropColumn(
                name: "SETTLED_QTY",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropColumn(
                name: "SETTLED_UNIT_PRICE",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");

            migrationBuilder.DropColumn(
                name: "SETTLE_ACTION",
                schema: "PHARMACY",
                table: "PATIENT_MEDICINE_WALLETS");
        }
    }
}

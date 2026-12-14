using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingMedicines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BOOKING_MEDICINES",
                schema: "CLINIC",
                columns: table => new
                {
                    ID = table.Column<long>(type: "bigint", precision: 19, nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BOOKING_ID = table.Column<long>(type: "bigint", precision: 19, nullable: false),
                    MEDICINE_ID = table.Column<int>(type: "integer", precision: 10, nullable: false),
                    NURSE_ID = table.Column<int>(type: "integer", precision: 10, nullable: false),
                    QUANTITY = table.Column<int>(type: "integer", nullable: false),
                    UNIT_PRICE = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TOTAL_PRICE = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ISSUED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BOOKING_MEDICINES", x => x.ID);
                    table.CheckConstraint("ck_booking_medicines_qty_pos", "\"QUANTITY\" > 0");
                    table.ForeignKey(
                        name: "FK_BOOKING_MEDICINES_BOOKINGS_BOOKING_ID",
                        column: x => x.BOOKING_ID,
                        principalSchema: "CLINIC",
                        principalTable: "BOOKINGS",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BOOKING_MEDICINES_MEDICINES_MEDICINE_ID",
                        column: x => x.MEDICINE_ID,
                        principalSchema: "PHARMACY",
                        principalTable: "MEDICINES",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BOOKING_MEDICINES_NURSES_NURSE_ID",
                        column: x => x.NURSE_ID,
                        principalSchema: "HRM",
                        principalTable: "NURSES",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BOOKING_MEDICINES_BOOKING_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES",
                column: "BOOKING_ID");

            migrationBuilder.CreateIndex(
                name: "IX_BOOKING_MEDICINES_MEDICINE_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES",
                column: "MEDICINE_ID");

            migrationBuilder.CreateIndex(
                name: "IX_BOOKING_MEDICINES_NURSE_ID",
                schema: "CLINIC",
                table: "BOOKING_MEDICINES",
                column: "NURSE_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BOOKING_MEDICINES",
                schema: "CLINIC");
        }
    }
}

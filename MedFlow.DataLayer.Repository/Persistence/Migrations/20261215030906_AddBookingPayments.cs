using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BOOKING_PAYMENTS",
                schema: "CLINIC",
                columns: table => new
                {
                    ID = table.Column<long>(type: "bigint", precision: 19, nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BOOKING_ID = table.Column<long>(type: "bigint", precision: 19, nullable: false),
                    AMOUNT = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    METHOD = table.Column<int>(type: "integer", nullable: false),
                    NOTE = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RECEIVED_BY_USER_ID = table.Column<long>(type: "bigint", precision: 19, nullable: true),
                    RECEIVED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BOOKING_PAYMENTS", x => x.ID);
                    table.CheckConstraint("ck_booking_payments_amount_pos", "\"AMOUNT\" > 0");
                    table.ForeignKey(
                        name: "FK_BOOKING_PAYMENTS_BOOKINGS_BOOKING_ID",
                        column: x => x.BOOKING_ID,
                        principalSchema: "CLINIC",
                        principalTable: "BOOKINGS",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BOOKING_PAYMENTS_USERS_RECEIVED_BY_USER_ID",
                        column: x => x.RECEIVED_BY_USER_ID,
                        principalSchema: "IDM",
                        principalTable: "USERS",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BOOKING_PAYMENTS_BOOKING_ID",
                schema: "CLINIC",
                table: "BOOKING_PAYMENTS",
                column: "BOOKING_ID");

            migrationBuilder.CreateIndex(
                name: "IX_BOOKING_PAYMENTS_RECEIVED_AT",
                schema: "CLINIC",
                table: "BOOKING_PAYMENTS",
                column: "RECEIVED_AT");

            migrationBuilder.CreateIndex(
                name: "IX_BOOKING_PAYMENTS_RECEIVED_BY_USER_ID",
                schema: "CLINIC",
                table: "BOOKING_PAYMENTS",
                column: "RECEIVED_BY_USER_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BOOKING_PAYMENTS",
                schema: "CLINIC");
        }
    }
}

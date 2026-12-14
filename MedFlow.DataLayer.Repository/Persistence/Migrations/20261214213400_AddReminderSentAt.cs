using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReminderSentAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "REMINDER_SENT_AT",
                schema: "CLINIC",
                table: "SESSIONS",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "REMINDER_SENT_AT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "REMINDER_SENT_AT",
                schema: "CLINIC",
                table: "SESSIONS");

            migrationBuilder.DropColumn(
                name: "REMINDER_SENT_AT",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

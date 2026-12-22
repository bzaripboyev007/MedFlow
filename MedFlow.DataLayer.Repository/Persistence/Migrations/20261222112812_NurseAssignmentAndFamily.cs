using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NurseAssignmentAndFamily : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RELATION",
                schema: "ADM",
                table: "PATIENTS",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ASSIGN_ALERT_SENT_AT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NURSE_ASSIGNED_AT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NURSE_CONFIRMED_AT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "REASSIGN_REASON",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SKIPPED_NURSE_IDS",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RELATION",
                schema: "ADM",
                table: "PATIENTS");

            migrationBuilder.DropColumn(
                name: "ASSIGN_ALERT_SENT_AT",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "NURSE_ASSIGNED_AT",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "NURSE_CONFIRMED_AT",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "REASSIGN_REASON",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "SKIPPED_NURSE_IDS",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

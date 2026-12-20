using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BookingVisitTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ARRIVED_AT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FINISHED_AT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "STARTED_AT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "timestamp with time zone",
                nullable: true);

            // Eski bronlar: bosqich vaqtlarini audit logdagi holat o'zgarishlaridan to'ldiramiz.
            // AUDIT_LOGS.CREATED_AT - haqiqiy UTC; yangi ustunlar klinika devor soatida (UTC+5, +00:00 bilan).
            foreach (var (column, status) in new[] { ("ARRIVED_AT", 2), ("STARTED_AT", 6), ("FINISHED_AT", 22) })
            {
                migrationBuilder.Sql($@"
UPDATE ""CLINIC"".""BOOKINGS"" b
SET ""{column}"" = a.t
FROM (
    SELECT ""ENTITY_ID"", MIN(""CREATED_AT"") + interval '5 hours' AS t
    FROM ""ADM"".""AUDIT_LOGS""
    WHERE ""ENTITY"" = 'Booking' AND ""CHANGES"" -> 'StatusId' ->> 'New' = '{status}'
    GROUP BY ""ENTITY_ID""
) a
WHERE a.""ENTITY_ID"" = b.""ID""::text AND b.""{column}"" IS NULL;");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ARRIVED_AT",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "FINISHED_AT",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "STARTED_AT",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

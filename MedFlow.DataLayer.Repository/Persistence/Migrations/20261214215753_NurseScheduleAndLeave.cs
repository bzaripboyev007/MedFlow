using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NurseScheduleAndLeave : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NURSE_LEAVES",
                schema: "HRM",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", precision: 10, nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NURSE_ID = table.Column<int>(type: "integer", precision: 10, nullable: false),
                    FROM_DATE = table.Column<DateTime>(type: "date", nullable: false),
                    TO_DATE = table.Column<DateTime>(type: "date", nullable: false),
                    REASON = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CREATED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NURSE_LEAVES", x => x.ID);
                    table.CheckConstraint("ck_nurse_leave_range", "\"FROM_DATE\" <= \"TO_DATE\"");
                    table.ForeignKey(
                        name: "FK_NURSE_LEAVES_NURSES_NURSE_ID",
                        column: x => x.NURSE_ID,
                        principalSchema: "HRM",
                        principalTable: "NURSES",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NURSE_WORK_SCHEDULES",
                schema: "HRM",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", precision: 10, nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NURSE_ID = table.Column<int>(type: "integer", precision: 10, nullable: false),
                    DAY_OF_WEEK = table.Column<int>(type: "integer", nullable: false),
                    START_MINUTES = table.Column<int>(type: "integer", nullable: false),
                    END_MINUTES = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NURSE_WORK_SCHEDULES", x => x.ID);
                    table.CheckConstraint("ck_nurse_schedule_day", "\"DAY_OF_WEEK\" BETWEEN 1 AND 7");
                    table.CheckConstraint("ck_nurse_schedule_range", "\"START_MINUTES\" >= 0 AND \"END_MINUTES\" <= 1440 AND \"START_MINUTES\" < \"END_MINUTES\"");
                    table.ForeignKey(
                        name: "FK_NURSE_WORK_SCHEDULES_NURSES_NURSE_ID",
                        column: x => x.NURSE_ID,
                        principalSchema: "HRM",
                        principalTable: "NURSES",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NURSE_LEAVES_NURSE_ID_FROM_DATE_TO_DATE",
                schema: "HRM",
                table: "NURSE_LEAVES",
                columns: new[] { "NURSE_ID", "FROM_DATE", "TO_DATE" });

            migrationBuilder.CreateIndex(
                name: "IX_NURSE_WORK_SCHEDULES_NURSE_ID_DAY_OF_WEEK",
                schema: "HRM",
                table: "NURSE_WORK_SCHEDULES",
                columns: new[] { "NURSE_ID", "DAY_OF_WEEK" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NURSE_LEAVES",
                schema: "HRM");

            migrationBuilder.DropTable(
                name: "NURSE_WORK_SCHEDULES",
                schema: "HRM");
        }
    }
}

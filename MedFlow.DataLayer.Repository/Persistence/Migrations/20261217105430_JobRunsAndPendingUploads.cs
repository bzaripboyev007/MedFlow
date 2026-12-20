using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class JobRunsAndPendingUploads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "JOB_RUNS",
                schema: "ADM",
                columns: table => new
                {
                    NAME = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RUN_DATE = table.Column<DateTime>(type: "date", nullable: false),
                    CREATED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JOB_RUNS", x => new { x.NAME, x.RUN_DATE });
                });

            migrationBuilder.CreateTable(
                name: "PENDING_UPLOADS",
                schema: "ADM",
                columns: table => new
                {
                    STORAGE_KEY = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CREATED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PENDING_UPLOADS", x => x.STORAGE_KEY);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JOB_RUNS",
                schema: "ADM");

            migrationBuilder.DropTable(
                name: "PENDING_UPLOADS",
                schema: "ADM");
        }
    }
}

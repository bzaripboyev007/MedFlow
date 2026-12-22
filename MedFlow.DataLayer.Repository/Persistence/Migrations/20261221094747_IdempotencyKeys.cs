using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IdempotencyKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IDEMPOTENCY_KEYS",
                schema: "ADM",
                columns: table => new
                {
                    KEY_HASH = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    REQUEST_HASH = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    STATUS_CODE = table.Column<int>(type: "integer", nullable: true),
                    RESPONSE_BODY = table.Column<string>(type: "text", nullable: true),
                    CREATED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IDEMPOTENCY_KEYS", x => x.KEY_HASH);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IDEMPOTENCY_KEYS",
                schema: "ADM");
        }
    }
}

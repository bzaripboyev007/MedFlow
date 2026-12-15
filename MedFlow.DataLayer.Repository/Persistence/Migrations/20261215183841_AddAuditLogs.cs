using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AUDIT_LOGS",
                schema: "ADM",
                columns: table => new
                {
                    ID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    USER_ID = table.Column<long>(type: "bigint", nullable: true),
                    ENTITY = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ENTITY_ID = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ACTION = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CHANGES = table.Column<string>(type: "jsonb", nullable: false),
                    CREATED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AUDIT_LOGS", x => x.ID);
                    table.ForeignKey(
                        name: "FK_AUDIT_LOGS_USERS_USER_ID",
                        column: x => x.USER_ID,
                        principalSchema: "IDM",
                        principalTable: "USERS",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AUDIT_LOGS_CREATED_AT",
                schema: "ADM",
                table: "AUDIT_LOGS",
                column: "CREATED_AT");

            migrationBuilder.CreateIndex(
                name: "IX_AUDIT_LOGS_ENTITY_ENTITY_ID",
                schema: "ADM",
                table: "AUDIT_LOGS",
                columns: new[] { "ENTITY", "ENTITY_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_AUDIT_LOGS_USER_ID",
                schema: "ADM",
                table: "AUDIT_LOGS",
                column: "USER_ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AUDIT_LOGS",
                schema: "ADM");
        }
    }
}

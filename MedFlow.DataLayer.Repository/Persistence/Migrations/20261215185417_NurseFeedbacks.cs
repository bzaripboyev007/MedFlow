using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NurseFeedbacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NURSE_FEEDBACKS",
                schema: "CLINIC",
                columns: table => new
                {
                    ID = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NURSE_ID = table.Column<int>(type: "integer", precision: 10, nullable: false),
                    BOOKING_ID = table.Column<long>(type: "bigint", nullable: true),
                    COURSE_ID = table.Column<long>(type: "bigint", nullable: true),
                    SCORE = table.Column<int>(type: "integer", nullable: false),
                    COMMENT = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SOURCE = table.Column<int>(type: "integer", nullable: false),
                    CREATED_AT = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NURSE_FEEDBACKS", x => x.ID);
                    table.CheckConstraint("ck_nurse_feedback_score", "\"SCORE\" BETWEEN 1 AND 5");
                    table.CheckConstraint("ck_nurse_feedback_target", "num_nonnulls(\"BOOKING_ID\", \"COURSE_ID\") = 1");
                    table.ForeignKey(
                        name: "FK_NURSE_FEEDBACKS_BOOKINGS_BOOKING_ID",
                        column: x => x.BOOKING_ID,
                        principalSchema: "CLINIC",
                        principalTable: "BOOKINGS",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NURSE_FEEDBACKS_NURSES_NURSE_ID",
                        column: x => x.NURSE_ID,
                        principalSchema: "HRM",
                        principalTable: "NURSES",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NURSE_FEEDBACKS_TREATMENT_COURSES_COURSE_ID",
                        column: x => x.COURSE_ID,
                        principalSchema: "CLINIC",
                        principalTable: "TREATMENT_COURSES",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NURSE_FEEDBACKS_BOOKING_ID",
                schema: "CLINIC",
                table: "NURSE_FEEDBACKS",
                column: "BOOKING_ID",
                unique: true,
                filter: "\"BOOKING_ID\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NURSE_FEEDBACKS_COURSE_ID",
                schema: "CLINIC",
                table: "NURSE_FEEDBACKS",
                column: "COURSE_ID",
                unique: true,
                filter: "\"COURSE_ID\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NURSE_FEEDBACKS_NURSE_ID_ID",
                schema: "CLINIC",
                table: "NURSE_FEEDBACKS",
                columns: new[] { "NURSE_ID", "ID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NURSE_FEEDBACKS",
                schema: "CLINIC");
        }
    }
}

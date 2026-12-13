using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropPlainTextPasswordColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // IF EXISTS: ba'zi bazalarda ustun avvalroq (20261213090000 migratsiyasi bilan) o'chirilgan.
            // Ikki tarmoq birlashganda shu migratsiya qoldirildi, u qayta ishlaganda xato bermasligi kerak.
            migrationBuilder.Sql("ALTER TABLE \"IDM\".\"USERS\" DROP COLUMN IF EXISTS \"PASSWORD\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PASSWORD",
                schema: "IDM",
                table: "USERS",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);
        }
    }
}

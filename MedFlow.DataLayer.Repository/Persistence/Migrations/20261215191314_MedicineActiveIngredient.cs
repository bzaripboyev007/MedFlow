using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MedicineActiveIngredient : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ACTIVE_INGREDIENT",
                schema: "PHARMACY",
                table: "MEDICINES",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ACTIVE_INGREDIENT",
                schema: "PHARMACY",
                table: "MEDICINES");
        }
    }
}

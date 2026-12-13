using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <summary>
    /// Statuslar spravochnigi ADM.ENUM_STATUS yaratiladi va to'ldiriladi, CLINIC.BOOKINGS.STATUS_ID
    /// unga tashqi kalit (FK) bilan bog'lanadi. Mavjud STATUS_ID qiymatlari (1,2,5,6,21,22) spravochnikda bor.
    /// </summary>
    public partial class AddEnumStatusDictionary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Statuslar spravochnigi uchun yangi ADM sxemasi (bo'lsa - tegilmaydi)
            migrationBuilder.EnsureSchema(name: "ADM");

            migrationBuilder.CreateTable(
                name: "ENUM_STATUS",
                schema: "ADM",
                columns: table => new
                {
                    ID = table.Column<int>(type: "integer", precision: 10, nullable: false),
                    CODE = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    NAME_RU = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NAME_UZ_CYRL = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NAME_UZ = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NAME_EN = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ENUM_STATUS", x => x.ID);
                });

            migrationBuilder.InsertData(
                schema: "ADM",
                table: "ENUM_STATUS",
                columns: new[] { "ID", "CODE", "NAME_EN", "NAME_RU", "NAME_UZ", "NAME_UZ_CYRL" },
                values: new object[,]
                {
                    { 1, "CREATED", "Created", "Создан", "Yangi", "Яратилган" },
                    { 2, "ACCEPTED", "Accepted", "Принят", "Kelgan", "Келган" },
                    { 5, "DELETED", "Deleted", "Удален", "O'chirildi", "Ўчирилган" },
                    { 6, "EXECUTING", "Executing", "Выполняется", "Jarayonda", "Жараёнда" },
                    { 21, "CANCELED", "Canceled", "Отменено", "Bekor qilindi", "Бекор қилинди" },
                    { 22, "FINISHED", "Finished", "Завершён", "Yakunlandi", "Якунланди" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_BOOKINGS_STATUS_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "STATUS_ID");

            migrationBuilder.CreateIndex(
                name: "IX_ENUM_STATUS_CODE",
                schema: "ADM",
                table: "ENUM_STATUS",
                column: "CODE",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_BOOKINGS_ENUM_STATUS_STATUS_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                column: "STATUS_ID",
                principalSchema: "ADM",
                principalTable: "ENUM_STATUS",
                principalColumn: "ID",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BOOKINGS_ENUM_STATUS_STATUS_ID",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropTable(
                name: "ENUM_STATUS",
                schema: "ADM");

            migrationBuilder.DropIndex(
                name: "IX_BOOKINGS_STATUS_ID",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

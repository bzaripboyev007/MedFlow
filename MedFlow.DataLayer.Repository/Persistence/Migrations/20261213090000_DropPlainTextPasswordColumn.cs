using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MedFlow.DataLayer.Repository.Persistence;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <summary>
    /// IDM.USERS.PASSWORD ustunida parollar ochiq matnda saqlanardi - xavfsizlik uchun olib tashlanadi.
    /// Tizimga kirish faqat PASSWORD_HASH (BCrypt) orqali ishlaydi. Down() ustunni bo'sh holda qaytaradi:
    /// o'chirilgan parollarni tiklab bo'lmaydi.
    /// </summary>
    [DbContext(typeof(MedFlowDbContext))]
    [Migration("20261213090000_DropPlainTextPasswordColumn")]
    public partial class DropPlainTextPasswordColumn : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PASSWORD",
                schema: "IDM",
                table: "USERS");
        }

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

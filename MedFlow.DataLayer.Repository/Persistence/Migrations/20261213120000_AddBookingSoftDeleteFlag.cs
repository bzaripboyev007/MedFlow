using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MedFlow.DataLayer.Repository.Persistence;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <summary>
    /// Bron o'chirilganda endi STATUS o'zgarmaydi: alohida IS_DELETED belgisi qo'yiladi.
    /// Shunda o'chirilgan bron bemor/hamshiradan yashiriladi, lekin dashboard va tushum
    /// hisobotida asl holati bilan qoladi. Avval "O'chirildi" statusi bilan o'chirilgan
    /// eski yozuvlar ham IS_DELETED = true deb belgilanadi (ularning asl statusi tiklanmaydi).
    /// </summary>
    [DbContext(typeof(MedFlowDbContext))]
    [Migration("20261213120000_AddBookingSoftDeleteFlag")]
    public partial class AddBookingSoftDeleteFlag : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IS_DELETED",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DELETED_AT",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE \"CLINIC\".\"BOOKINGS\" SET \"IS_DELETED\" = TRUE WHERE \"STATUS\" = 'O''chirildi';");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DELETED_AT",
                schema: "CLINIC",
                table: "BOOKINGS");

            migrationBuilder.DropColumn(
                name: "IS_DELETED",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MedFlow.DataLayer.Repository.Persistence;

#nullable disable

namespace MedFlow.DataLayer.Repository.Persistence.Migrations
{
    /// <summary>
    /// Bron holati matn (STATUS) o'rniga ID (STATUS_ID) bilan saqlanadi - StatusIdConst.
    /// Mavjud yozuvlar o'tkaziladi: Yangi=1, Kelgan=2, O'chirildi=5, Jarayonda=6,
    /// Bekor qilindi=21, Yakunlandi=22. Down() matnni qaytadan tiklaydi.
    /// </summary>
    [DbContext(typeof(MedFlowDbContext))]
    [Migration("20261213130000_BookingStatusToStatusId")]
    public partial class BookingStatusToStatusId : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "STATUS_ID",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.Sql(@"
UPDATE ""CLINIC"".""BOOKINGS"" SET ""STATUS_ID"" = CASE ""STATUS""
    WHEN 'Yangi' THEN 1
    WHEN 'Kelgan' THEN 2
    WHEN 'O''chirildi' THEN 5
    WHEN 'Jarayonda' THEN 6
    WHEN 'Bekor qilindi' THEN 21
    WHEN 'Yakunlandi' THEN 22
    ELSE 1
END;");

            migrationBuilder.DropColumn(
                name: "STATUS",
                schema: "CLINIC",
                table: "BOOKINGS");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "STATUS",
                schema: "CLINIC",
                table: "BOOKINGS",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Yangi");

            migrationBuilder.Sql(@"
UPDATE ""CLINIC"".""BOOKINGS"" SET ""STATUS"" = CASE ""STATUS_ID""
    WHEN 2 THEN 'Kelgan'
    WHEN 5 THEN 'O''chirildi'
    WHEN 6 THEN 'Jarayonda'
    WHEN 21 THEN 'Bekor qilindi'
    WHEN 22 THEN 'Yakunlandi'
    ELSE 'Yangi'
END;");

            migrationBuilder.DropColumn(
                name: "STATUS_ID",
                schema: "CLINIC",
                table: "BOOKINGS");
        }
    }
}

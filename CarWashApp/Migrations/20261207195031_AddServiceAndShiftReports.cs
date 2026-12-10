using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarWashApp.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceAndShiftReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Service",
                table: "Transactions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShiftReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ShiftStartUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ShiftEndUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ClaimedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftReports", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftReports_ShiftStartUtc",
                table: "ShiftReports",
                column: "ShiftStartUtc",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShiftReports");

            migrationBuilder.DropColumn(
                name: "Service",
                table: "Transactions");
        }
    }
}

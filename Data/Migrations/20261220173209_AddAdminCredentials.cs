using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeatherBenchmark.Data.Migrations;

/// <inheritdoc />
public partial class _20261220173209_AddAdminCredentials : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AdminCredentials",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                PasswordHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminCredentials", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AdminCredentials");
    }
}

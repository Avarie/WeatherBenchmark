using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeatherBenchmark.Data.Migrations;

/// <inheritdoc />
public partial class _20261221201607_RenameCountryToCountryCodeAddCountryName : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "Country",
            table: "Locations",
            newName: "CountryCode");

        migrationBuilder.AddColumn<string>(
            name: "CountryName",
            table: "Locations",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "");

        migrationBuilder.UpdateData(
            table: "Locations",
            keyColumn: "Id",
            keyValue: 1,
            column: "CountryName",
            value: "Ukraine");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CountryName",
            table: "Locations");

        migrationBuilder.RenameColumn(
            name: "CountryCode",
            table: "Locations",
            newName: "Country");
    }
}

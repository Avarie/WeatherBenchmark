using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeatherBenchmark.Data.Migrations;

/// <inheritdoc />
public partial class _20261221200532_AddLocationCountryAndSourceIds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Country",
            table: "Locations",
            type: "nvarchar(2)",
            maxLength: 2,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "SourceLocationIds",
            table: "Locations",
            type: "nvarchar(1000)",
            maxLength: 1000,
            nullable: false,
            defaultValue: "{}"); // no IDs yet: an empty JSON object

        migrationBuilder.UpdateData(
            table: "Locations",
            keyColumn: "Id",
            keyValue: 1,
            columns: new[] { "Country", "SourceLocationIds" },
            values: new object[] { "UA", "{}" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Country",
            table: "Locations");

        migrationBuilder.DropColumn(
            name: "SourceLocationIds",
            table: "Locations");
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeatherBenchmark.Data.Migrations;

/// <inheritdoc />
public partial class _20261220155249_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Locations",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Latitude = table.Column<double>(type: "float", nullable: false),
                Longitude = table.Column<double>(type: "float", nullable: false),
                TimeZoneId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Locations", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "WeatherRecords",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                LocationId = table.Column<int>(type: "int", nullable: false),
                Source = table.Column<int>(type: "int", nullable: false),
                RecordType = table.Column<int>(type: "int", nullable: false),
                FetchedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                TargetTimeUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                LeadTimeHours = table.Column<int>(type: "int", nullable: false),
                IntervalHours = table.Column<int>(type: "int", nullable: false),
                TemperatureC = table.Column<double>(type: "float", nullable: false),
                FeelsLikeC = table.Column<double>(type: "float", nullable: true),
                MinTemperatureC = table.Column<double>(type: "float", nullable: true),
                MaxTemperatureC = table.Column<double>(type: "float", nullable: true),
                PrecipitationMm = table.Column<double>(type: "float", nullable: false),
                RainMm = table.Column<double>(type: "float", nullable: true),
                SnowMm = table.Column<double>(type: "float", nullable: true),
                PrecipitationProbabilityPercent = table.Column<int>(type: "int", nullable: true),
                WindSpeedMs = table.Column<double>(type: "float", nullable: false),
                WindGustMs = table.Column<double>(type: "float", nullable: true),
                WindDirectionDeg = table.Column<int>(type: "int", nullable: true),
                HumidityPercent = table.Column<int>(type: "int", nullable: true),
                PressureHpa = table.Column<double>(type: "float", nullable: true),
                CloudCoverPercent = table.Column<int>(type: "int", nullable: true),
                VisibilityMeters = table.Column<int>(type: "int", nullable: true),
                UvIndex = table.Column<double>(type: "float", nullable: true),
                WeatherCode = table.Column<int>(type: "int", nullable: true),
                ConditionText = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WeatherRecords", x => x.Id);
                table.ForeignKey(
                    name: "FK_WeatherRecords_Locations_LocationId",
                    column: x => x.LocationId,
                    principalTable: "Locations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "Locations",
            columns: new[] { "Id", "IsActive", "Latitude", "Longitude", "Name", "TimeZoneId" },
            values: new object[] { 1, true, 49.993499999999997, 36.230400000000003, "Kharkiv", "Europe/Kyiv" });

        migrationBuilder.CreateIndex(
            name: "IX_WeatherRecords_LocationId_Source_RecordType_TargetTimeUtc",
            table: "WeatherRecords",
            columns: new[] { "LocationId", "Source", "RecordType", "TargetTimeUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WeatherRecords");

        migrationBuilder.DropTable(
            name: "Locations");
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeatherBenchmark.Data.Migrations;

/// <inheritdoc />
public partial class _20261220184712_AddForecastBulkId : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "BulkId",
            table: "WeatherRecords",
            type: "datetime2",
            nullable: true);

        // Existing forecasts: the bulk is the UTC day they were fetched (RecordType 1 = Forecast).
        migrationBuilder.Sql("""
            UPDATE WeatherRecords
            SET BulkId = CAST(CAST(FetchedAtUtc AS date) AS datetime2)
            WHERE RecordType = 1;
            """);

        // One bulk per day per location and source: where a day was fetched more than once,
        // keep only its latest fetch, as the forecast job now does.
        migrationBuilder.Sql("""
            DELETE r
            FROM WeatherRecords r
            JOIN (
                SELECT LocationId, Source, BulkId, MAX(FetchedAtUtc) AS LastFetch
                FROM WeatherRecords
                WHERE RecordType = 1
                GROUP BY LocationId, Source, BulkId
            ) latest ON latest.LocationId = r.LocationId AND latest.Source = r.Source AND latest.BulkId = r.BulkId
            WHERE r.RecordType = 1 AND r.FetchedAtUtc < latest.LastFetch;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_WeatherRecords_LocationId_Source_BulkId",
            table: "WeatherRecords",
            columns: new[] { "LocationId", "Source", "BulkId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_WeatherRecords_LocationId_Source_BulkId",
            table: "WeatherRecords");

        migrationBuilder.DropColumn(
            name: "BulkId",
            table: "WeatherRecords");
    }
}

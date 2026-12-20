using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WeatherBenchmark.Data.Migrations;

/// <inheritdoc />
public partial class _20261220183440_MoveSmallSettingsToSettingsTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Settings",
            columns: table => new
            {
                Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                JsonValue = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Settings", x => x.Key);
            });

        // Copy what the old tables hold into Settings, in the JSON shapes SettingsStore reads
        // (camelCase, enums by name, UTC times ending in "Z"). Then drop the old tables.
        const string sourceName =
            "CASE Source WHEN 1 THEN 'OpenMeteoEcmwf' WHEN 2 THEN 'OpenMeteoGfs' WHEN 3 THEN 'OpenWeatherMap' " +
            "WHEN 4 THEN 'WeatherApi' WHEN 5 THEN 'MetNo' ELSE CAST(Source AS varchar(11)) END";
        const string utc = "CONVERT(varchar(33), UpdatedAtUtc, 127) + 'Z'";

        migrationBuilder.Sql($$"""
            INSERT INTO Settings ([Key], JsonValue)
            SELECT 'Admin:Password',
                   CONCAT('{"passwordHash":"', STRING_ESCAPE(PasswordHash, 'json'), '","updatedAtUtc":"', {{utc}}, '"}')
            FROM AdminCredentials WHERE Id = 1;

            IF EXISTS (SELECT 1 FROM ShownCurrentSources)
                INSERT INTO Settings ([Key], JsonValue)
                SELECT 'FrontPage:CurrentSources',
                       CONCAT('{"showAllCurrentSources":false,"currentSources":[',
                              STRING_AGG(CONCAT('"', {{sourceName}}, '"'), ',') WITHIN GROUP (ORDER BY Source), ']}')
                FROM ShownCurrentSources;

            IF EXISTS (SELECT 1 FROM SourceApiKeys)
                INSERT INTO Settings ([Key], JsonValue)
                SELECT 'ApiKeys',
                       CONCAT('{', STRING_AGG(CAST(CONCAT('"', {{sourceName}}, '":{"apiKey":"', STRING_ESCAPE(ApiKey, 'json'),
                                                         '","updatedAtUtc":"', {{utc}}, '"}') AS nvarchar(max)), ','), '}')
                FROM SourceApiKeys;
            """);

        migrationBuilder.DropTable(
            name: "AdminCredentials");

        migrationBuilder.DropTable(
            name: "ShownCurrentSources");

        migrationBuilder.DropTable(
            name: "SourceApiKeys");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Settings");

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

        migrationBuilder.CreateTable(
            name: "ShownCurrentSources",
            columns: table => new
            {
                Source = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ShownCurrentSources", x => x.Source);
            });

        migrationBuilder.CreateTable(
            name: "SourceApiKeys",
            columns: table => new
            {
                Source = table.Column<int>(type: "int", nullable: false),
                ApiKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SourceApiKeys", x => x.Source);
            });
    }
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using WeatherBenchmark.Helpers;
using WeatherBenchmark.Models;

namespace WeatherBenchmark.Data;

public class WeatherBenchmarkDbContext(DbContextOptions<WeatherBenchmarkDbContext> options) : DbContext(options)
{
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<WeatherRecord> WeatherRecords => Set<WeatherRecord>();

    /// <summary>Small settings as key → JSON (admin password, front page, API keys). See SettingKeys.</summary>
    public DbSet<Setting> Settings => Set<Setting>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // The benchmark compares forecasts with actuals for the same place, source and hour.
        modelBuilder.Entity<WeatherRecord>()
            .HasIndex(r => new { r.LocationId, r.Source, r.RecordType, r.TargetTimeUtc });

        // Finding (and replacing) one day's forecast bulk of a location and source.
        modelBuilder.Entity<WeatherRecord>()
            .HasIndex(r => new { r.LocationId, r.Source, r.BulkId });

        // A location's IDs at sources, as one JSON column: { "GeoDataUA": "24550" }.
        modelBuilder.Entity<Location>()
            .Property(l => l.SourceLocationIds)
            .HasMaxLength(1000)
            .HasConversion(ids => ToJson(ids), json => FromJson(json),
                // Tells EF when the dictionary changed, so an edited ID is saved.
                new ValueComparer<Dictionary<string, string>>(
                    (a, b) => a!.Count == b!.Count && !a.Except(b).Any(),
                    ids => ids.Aggregate(0, (hash, id) => hash ^ HashCode.Combine(id.Key, id.Value)),
                    ids => new Dictionary<string, string>(ids)));

        // A starting location, so the jobs have something to collect.
        modelBuilder.Entity<Location>().HasData(new Location
        {
            Id = 1,
            Name = "Kharkiv",
            CountryCode = "UA",
            CountryName = "Ukraine",
            Latitude = 49.9935,
            Longitude = 36.2304,
            TimeZoneId = "Europe/Kyiv",
            IsActive = true,
        });
    }

    private static string ToJson(Dictionary<string, string> ids) => JsonSerializer.Serialize(ids);

    private static Dictionary<string, string> FromJson(string json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
}

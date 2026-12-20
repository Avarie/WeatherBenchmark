using Microsoft.EntityFrameworkCore;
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

        // A starting location, so the jobs have something to collect.
        modelBuilder.Entity<Location>().HasData(new Location
        {
            Id = 1,
            Name = "Kharkiv",
            Latitude = 49.9935,
            Longitude = 36.2304,
            TimeZoneId = "Europe/Kyiv",
            IsActive = true,
        });
    }
}

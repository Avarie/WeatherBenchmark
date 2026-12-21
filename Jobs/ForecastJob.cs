using Hangfire;
using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;
using WeatherBenchmark.Models;
using WeatherBenchmark.Services;
using WeatherBenchmark.Sources;

namespace WeatherBenchmark.Jobs;

/// <summary>
/// Collects hourly forecasts, daily at 09:00 UTC (scheduled in Program.cs). The scheduled run
/// only queues one job per active location and source; each of those fetches and saves that
/// one pair and is retried on its own, so a failure never repeats the pairs that worked.
/// Only sources that implement <see cref="IWeatherForecastSource"/> take part.
/// </summary>
public class ForecastJob(
    WeatherBenchmarkDbContext db,
    IEnumerable<IWeatherSource> sources,
    IBackgroundJobClient backgroundJobs,
    IApiKeyProvider apiKeys,
    ApiCallCounter callCounter,
    ILogger<ForecastJob> logger) : WeatherJobBase<IWeatherForecastSource>(db, sources, apiKeys, callCounter, logger)
{
    [JobDisplayName("Queue forecasts")]
    public Task QueueAsync(CancellationToken cancellationToken) =>
        ForEachActiveLocationAndSourceAsync((locationId, source) =>
            backgroundJobs.Enqueue<ForecastJob>(job => job.CollectAsync(locationId, source, CancellationToken.None)),
            cancellationToken);

    // Retries over about 3 hours; each record keeps the time it was actually fetched.
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = [300, 900, 1800, 3600, 3600])]
    [JobDisplayName("Forecast: location {0}, {1}")]
    public async Task CollectAsync(int locationId, WeatherSource source, CancellationToken cancellationToken)
    {
        if (await PrepareCallAsync(locationId, source, cancellationToken) is not var (forecastSource, location))
            return;

        var records = await forecastSource.GetForecastAsync(location);

        // An empty answer would wipe the day's bulk; fail instead, so the job is retried.
        if (records.Count == 0)
            throw new InvalidOperationException($"{source} returned no forecast for {location.Name}.");

        // One bulk per day per location and source: the bulk is the UTC day of the fetch.
        var bulkId = DateTime.SpecifyKind(records[0].FetchedAtUtc.Date, DateTimeKind.Utc);
        foreach (var record in records)
            record.BulkId = bulkId;

        // Replace that day's bulk (e.g. a second run the same day) in one transaction:
        // either the old bulk is gone and the new one stored, or nothing changes.
        await using var transaction = await Db.Database.BeginTransactionAsync(cancellationToken);

        var replaced = await Db.WeatherRecords
            .Where(r => r.RecordType == WeatherRecordType.Forecast
                && r.LocationId == locationId && r.Source == source && r.BulkId == bulkId)
            .ExecuteDeleteAsync(cancellationToken);

        Db.WeatherRecords.AddRange(records);
        await Db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Stored {Count} forecast records for {Location} from {Source}, bulk {Bulk:yyyy-MM-dd}{Replaced}.",
            records.Count, location.Name, source, bulkId,
            replaced > 0 ? $" (replaced {replaced} records from an earlier run today)" : "");
    }
}

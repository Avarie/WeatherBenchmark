using Hangfire;
using WeatherBenchmark.Data;
using WeatherBenchmark.Models;
using WeatherBenchmark.Services;
using WeatherBenchmark.Sources;

namespace WeatherBenchmark.Jobs;

/// <summary>
/// Collects current conditions, hourly (scheduled in Program.cs). The scheduled run only
/// queues one job per active location and source; each of those fetches and saves that
/// one pair and is retried on its own, so a failure never repeats the pairs that worked.
/// Only sources that implement <see cref="IWeatherCurrentSource"/> take part.
/// </summary>
public class CurrentConditionsJob(
    WeatherBenchmarkDbContext db,
    IEnumerable<IWeatherSource> sources,
    IBackgroundJobClient backgroundJobs,
    IApiKeyProvider apiKeys,
    ApiCallCounter callCounter,
    ILogger<CurrentConditionsJob> logger) : WeatherJobBase<IWeatherCurrentSource>(db, sources, apiKeys, callCounter, logger)
{
    [JobDisplayName("Queue current conditions")]
    public Task QueueAsync(CancellationToken cancellationToken) =>
        ForEachActiveLocationAndSourceAsync((locationId, source) =>
            backgroundJobs.Enqueue<CurrentConditionsJob>(job => job.CollectAsync(locationId, source, CancellationToken.None)),
            cancellationToken);

    // Retries stay within the hour, before the next scheduled reading.
    [AutomaticRetry(Attempts = 3, DelaysInSeconds = [60, 300, 900])]
    [JobDisplayName("Current conditions: location {0}, {1}")]
    public async Task CollectAsync(int locationId, WeatherSource source, CancellationToken cancellationToken)
    {
        if (await PrepareCallAsync(locationId, source, cancellationToken) is not var (currentSource, location))
            return;

        var record = await currentSource.GetCurrentConditionsAsync(location);

        Db.WeatherRecords.Add(record);
        await Db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Stored current conditions for {Location} from {Source}.", location.Name, source);
    }
}

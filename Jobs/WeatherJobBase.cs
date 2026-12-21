using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;
using WeatherBenchmark.Models;
using WeatherBenchmark.Services;
using WeatherBenchmark.Sources;

namespace WeatherBenchmark.Jobs;

/// <summary>
/// What the collection jobs share. <typeparamref name="TSource"/> is the kind of data the job
/// collects (IWeatherCurrentSource or IWeatherForecastSource): only the registered sources that
/// implement it take part.
/// The Hangfire entry points (QueueAsync, CollectAsync) stay in each job, because Hangfire reads
/// their attributes (retries, display name) from the method a job points to.
/// </summary>
public abstract class WeatherJobBase<TSource>(
    WeatherBenchmarkDbContext db,
    IEnumerable<IWeatherSource> sources,
    IApiKeyProvider apiKeys,
    ApiCallCounter callCounter,
    ILogger logger)
    where TSource : class, IWeatherSource
{
    protected WeatherBenchmarkDbContext Db => db;

    /// <summary>
    /// Calls <paramref name="enqueue"/> once per active location and supported source; each job
    /// passes its own Hangfire Enqueue call, so the queued job points to its own CollectAsync.
    /// A source is queued only for the locations it supports (e.g. its countries; see IWeatherSource.Supports).
    /// </summary>
    protected async Task ForEachActiveLocationAndSourceAsync(Action<int, WeatherSource> enqueue, CancellationToken cancellationToken)
    {
        var locations = await db.Locations.AsNoTracking()
            .Where(l => l.IsActive)
            .ToListAsync(cancellationToken);

        foreach (var location in locations)
        {
            foreach (var source in sources.OfType<TSource>().Where(s => s.Supports(location)))
                enqueue(location.Id, source.Source);
        }
    }

    /// <summary>
    /// What a CollectAsync needs before it calls the API: the source and the location, or null when
    /// this call is to be skipped (logged; not an error, so Hangfire doesn't retry it):
    /// the source no longer supports <typeparamref name="TSource"/> or the location (e.g. its country),
    /// it needs an API key and none is set, or today's call limit is reached.
    /// Otherwise one call is counted against the source's daily limit, if it has one.
    /// </summary>
    protected async Task<(TSource Source, Location Location)?> PrepareCallAsync(
        int locationId, WeatherSource source, CancellationToken cancellationToken)
    {
        // A queued job can name a source that no longer supports TSource (or is no longer registered),
        // e.g. queued before a change: skip it rather than fail and retry for nothing.
        if (sources.SingleOrDefault(s => s.Source == source) is not TSource weatherSource)
            return null;

        var location = await db.Locations.AsNoTracking().SingleAsync(l => l.Id == locationId, cancellationToken);

        // The location may have changed since the job was queued.
        if (!weatherSource.Supports(location))
        {
            logger.LogInformation("Skipped {Source} for {Location}: the source doesn't support it (country code \"{CountryCode}\"; the source covers: {Countries}).",
                source, location.Name, location.CountryCode, weatherSource.SupportedCountries.Length == 0 ? "all" : string.Join(", ", weatherSource.SupportedCountries));
            return null;
        }

        if (weatherSource.RequiresApiKey && string.IsNullOrEmpty(await apiKeys.GetApiKeyAsync(source, cancellationToken)))
        {
            logger.LogWarning("Skipped {Source} for {Location}: no API key is set (Admin page, API keys).", source, location.Name);
            return null;
        }

        if (!await callCounter.TryReserveAsync(weatherSource, cancellationToken))
        {
            logger.LogWarning("Skipped {Source} for {Location}: today's limit of {Limit} API calls (UTC day) is reached.",
                source, location.Name, weatherSource.MaxCallsPerDay);
            return null;
        }

        return (weatherSource, location);
    }
}

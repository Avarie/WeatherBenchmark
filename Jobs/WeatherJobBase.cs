using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;
using WeatherBenchmark.Models;
using WeatherBenchmark.Sources;

namespace WeatherBenchmark.Jobs;

/// <summary>
/// What the collection jobs share. <typeparamref name="TSource"/> is the kind of data the job
/// collects (IWeatherCurrentSource or IWeatherForecastSource): only the registered sources that
/// implement it take part.
/// The Hangfire entry points (QueueAsync, CollectAsync) stay in each job, because Hangfire reads
/// their attributes (retries, display name) from the method a job points to.
/// </summary>
public abstract class WeatherJobBase<TSource>(WeatherBenchmarkDbContext db, IEnumerable<IWeatherSource> sources)
    where TSource : class, IWeatherSource
{
    protected WeatherBenchmarkDbContext Db => db;

    /// <summary>
    /// Calls <paramref name="enqueue"/> once per active location and supported source; each job
    /// passes its own Hangfire Enqueue call, so the queued job points to its own CollectAsync.
    /// </summary>
    protected async Task ForEachActiveLocationAndSourceAsync(Action<int, WeatherSource> enqueue, CancellationToken cancellationToken)
    {
        var locationIds = await db.Locations
            .Where(l => l.IsActive)
            .Select(l => l.Id)
            .ToListAsync(cancellationToken);

        foreach (var locationId in locationIds)
        {
            foreach (var source in sources.OfType<TSource>().Select(s => s.Source))
                enqueue(locationId, source);
        }
    }

    /// <summary>
    /// The registered source with this value, if it supports <typeparamref name="TSource"/>; else null.
    /// A queued job can name a source that no longer does (or is no longer registered), e.g. queued
    /// before a change: the job then skips it rather than fail and retry for nothing.
    /// </summary>
    protected TSource? FindSource(WeatherSource source) =>
        sources.SingleOrDefault(s => s.Source == source) as TSource;

    protected Task<Location> GetLocationAsync(int locationId, CancellationToken cancellationToken) =>
        db.Locations.AsNoTracking().SingleAsync(l => l.Id == locationId, cancellationToken);
}

using WeatherBenchmark.Models;
using WeatherBenchmark.Sources;

namespace WeatherBenchmark.Services;

/// <summary>
/// Counts the API calls sent to sources with a daily limit (<see cref="IWeatherSource.MaxCallsPerDay"/>),
/// per UTC day, in Settings ("ApiCalls:&lt;source&gt;"). A job reserves a call before sending it; once
/// the day's limit is reached, the rest of that day's calls are skipped.
/// A failed call counts too: the API has received it.
/// </summary>
public class ApiCallCounter(SettingsStore settings)
{
    // Hangfire runs several jobs at once: one reservation at a time, so two jobs can't both take the last call.
    // Enough for one app instance; several instances on one database would need a database lock.
    private static readonly SemaphoreSlim Lock = new(1, 1);

    private static DateOnly TodayUtc => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Calls sent to <paramref name="source"/> today (UTC).</summary>
    public async Task<int> GetTodayCountAsync(WeatherSource source, CancellationToken cancellationToken = default)
    {
        var calls = await settings.GetAsync<ApiCallsSetting>(SettingKeys.ApiCalls(source), cancellationToken);
        return calls is not null && calls.DayUtc == TodayUtc ? calls.Count : 0;
    }

    /// <summary>
    /// Counts one call to <paramref name="source"/> and returns true, or returns false (counting nothing)
    /// when today's limit is already reached. Always true for a source without a limit, and nothing is stored.
    /// </summary>
    public async Task<bool> TryReserveAsync(IWeatherSource source, CancellationToken cancellationToken = default)
    {
        if (source.MaxCallsPerDay <= 0)
            return true;

        await Lock.WaitAsync(cancellationToken);
        try
        {
            var count = await GetTodayCountAsync(source.Source, cancellationToken);
            if (count >= source.MaxCallsPerDay)
                return false;

            await settings.SetAsync(SettingKeys.ApiCalls(source.Source), new ApiCallsSetting(TodayUtc, count + 1), cancellationToken);
            return true;
        }
        finally
        {
            Lock.Release();
        }
    }
}

using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;
using WeatherBenchmark.Helpers;
using WeatherBenchmark.Models;

namespace WeatherBenchmark.Services;

/// <summary>
/// How good past forecasts were: takes the same forecast day (1st, 2nd, 3rd, ...) out of every bulk
/// and joins those days into one line per source, to compare with the real weather (the stored current conditions).
/// Goes back the given number of months, or to the oldest forecast when there is less data. Works from the stored
/// records only, so a new forecast source appears as soon as it has data.
/// </summary>
public class PastForecastQuery(WeatherBenchmarkDbContext db, SourceCatalog sources)
{
    /// <param name="months">How many months back; null for everything stored.</param>
    public async Task<PastForecastData> GetAsync(Location location, int? months, CancellationToken cancellationToken = default)
    {
        var nowUtc = DateTime.UtcNow;
        var records = db.WeatherRecords.AsNoTracking()
            .Where(r => r.LocationId == location.Id && r.TargetTimeUtc <= nowUtc);

        // By target time, not by bulk: day 10 of a bulk older than the period can still be in range.
        if (months is { } count)
        {
            var fromUtc = nowUtc.AddMonths(-count);
            records = records.Where(r => r.TargetTimeUtc >= fromUtc);
        }

        var forecasts = await Select(records.Where(r => r.RecordType == WeatherRecordType.Forecast && r.BulkId != null))
            .ToListAsync(cancellationToken);
        var actuals = await Select(records.Where(r => r.RecordType == WeatherRecordType.Actual))
            .ToListAsync(cancellationToken);

        return Build(location.TimeZoneId, forecasts, actuals, nowUtc, sources.GetTitle);
    }

    private static IQueryable<PastRecord> Select(IQueryable<WeatherRecord> records) =>
        records.Select(r => new PastRecord(
            r.Source, r.BulkId, r.TargetTimeUtc, r.TemperatureC, r.WindSpeedMs, r.HumidityPercent, r.IntervalHours));

    /// <summary>Builds the charts' data from records whose target time is already past.</summary>
    public static PastForecastData Build(
        string timeZoneId, IReadOnlyCollection<PastRecord> forecasts, IReadOnlyCollection<PastRecord> actuals,
        DateTime nowUtc, Func<WeatherSource, string> getTitle)
    {
        if (forecasts.Count == 0)
            return new PastForecastData { TimeZone = timeZoneId };

        var timeZone = TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var tz) ? tz : TimeZoneInfo.Utc;
        var fromUtc = forecasts.Min(r => r.TargetTimeUtc);

        return new PastForecastData
        {
            TimeZone = timeZoneId,
            From = ToUnixMs(fromUtc),
            To = ToUnixMs(nowUtc),
            Days = forecasts
                .GroupBy(r => ForecastDay(r, timeZone))
                .Where(day => day.Key >= 1)
                .OrderBy(day => day.Key)
                .Select(day => new PastForecastDay(day.Key, ToSeries(day, getTitle)))
                .ToList(),
            Actual = ToSeries(HourlyActuals(actuals).Where(r => r.TargetTimeUtc >= fromUtc && r.TargetTimeUtc <= nowUtc), getTitle),
        };
    }

    /// <summary>
    /// Which day of its bulk a record belongs to, by date only: 1 when it is for the bulk's own date, 2 for the
    /// next date, ... The bulk's time of day doesn't matter. Target dates are the location's local dates.
    /// </summary>
    private static int ForecastDay(PastRecord record, TimeZoneInfo timeZone)
    {
        var targetDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(record.TargetTimeUtc, timeZone));
        return targetDate.DayNumber - DateOnly.FromDateTime(record.BulkId!.Value).DayNumber + 1;
    }

    /// <summary>
    /// One reading per source and hour, set to the full hour so it lines up with the forecasts' hours.
    /// Readings taken between hours (e.g. 18:45, by a retry or a manual run) go to the nearest hour;
    /// when an hour has several, the one taken closest to it is used.
    /// </summary>
    private static IEnumerable<PastRecord> HourlyActuals(IEnumerable<PastRecord> actuals) => actuals
        .GroupBy(r => (r.Source, Hour: NearestHour(r.TargetTimeUtc)))
        .Select(g => g.MinBy(r => (r.TargetTimeUtc - g.Key.Hour).Duration())! with { TargetTimeUtc = g.Key.Hour });

    private static DateTime NearestHour(DateTime time)
    {
        var shifted = time.AddMinutes(30);
        return shifted.AddTicks(-(shifted.Ticks % TimeSpan.TicksPerHour));
    }

    private static List<PastSeries> ToSeries(IEnumerable<PastRecord> records, Func<WeatherSource, string> getTitle) => records
        .GroupBy(r => r.Source)
        .OrderBy(g => g.Key)
        .Select(g => new PastSeries(getTitle(g.Key), SourceCatalog.GetColorSlot(g.Key), g
            .OrderBy(r => r.TargetTimeUtc)
            .Select(r => new PastPoint(ToUnixMs(r.TargetTimeUtc), r.TemperatureC, r.WindSpeedMs, r.HumidityPercent, r.IntervalHours))
            .ToList()))
        .ToList();

    private static long ToUnixMs(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds();
}

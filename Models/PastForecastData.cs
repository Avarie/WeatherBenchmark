namespace WeatherBenchmark.Models;

/// <summary>
/// Past forecasts against the real weather, one chart per forecast day (see PastForecastQuery).
/// Sent as JSON by HomeController.PastForecasts and drawn by wwwroot/js/past-charts.js.
/// </summary>
public class PastForecastData
{
    /// <summary>IANA time zone of the location, used to label the time axis.</summary>
    public string TimeZone { get; init; } = "UTC";

    /// <summary>First and last moment of every chart (Unix ms); the same for all, so they line up.</summary>
    public long From { get; init; }
    public long To { get; init; }

    /// <summary>
    /// The real weather: the current conditions each source gave at the time, one line per source.
    /// The sources take these from weather models, not from station measurements.
    /// </summary>
    public List<PastSeries> Actual { get; init; } = [];

    /// <summary>Day 1, day 2, ...: only the days that have data. Empty when there are no past forecasts yet.</summary>
    public List<PastForecastDay> Days { get; init; } = [];
}

/// <summary>
/// The Day-th forecast day of every bulk, joined into one line per source.
/// Day 1 is the bulk's own date, day 2 the next date, and so on.
/// </summary>
public record PastForecastDay(int Day, List<PastSeries> Series);

/// <summary>ColorSlot: the source's fixed colour slot (1-8), as in ForecastSeries.</summary>
public record PastSeries(string Title, int ColorSlot, List<PastPoint> Points);

/// <summary>
/// T: target time (Unix ms); C: temperature, °C; W: wind speed, m/s; R: relative humidity, %;
/// H: hours the values stand for (IntervalHours).
/// Short names, because a month of data has tens of thousands of these.
/// </summary>
public record PastPoint(long T, double C, double W, int? R, int H);

/// <summary>The columns of a WeatherRecord that the past charts need. BulkId is null for actuals.</summary>
public record PastRecord(
    WeatherSource Source, DateTime? BulkId, DateTime TargetTimeUtc,
    double TemperatureC, double WindSpeedMs, int? HumidityPercent, int IntervalHours);

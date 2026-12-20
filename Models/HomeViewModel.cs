namespace WeatherBenchmark.Models;

public class HomeViewModel
{
    /// <summary>Active locations, for the location picker.</summary>
    public List<Location> Locations { get; init; } = [];

    /// <summary>The location shown; null when there are no active locations.</summary>
    public Location? Location { get; init; }

    /// <summary>The location's time zone; times on the page are shown in it.</summary>
    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Utc;

    /// <summary>The latest current-conditions reading from each source.</summary>
    public List<CurrentReading> Current { get; init; } = [];

    /// <summary>The latest forecast from each source, for the chart.</summary>
    public ForecastChartData Forecast { get; init; } = new();
}

public record CurrentReading(string Title, int ColorSlot, WeatherRecord Record);

/// <summary>Sent to the page as JSON and drawn by wwwroot/js/forecast-chart.js.</summary>
public class ForecastChartData
{
    /// <summary>IANA time zone of the location, used to label the time axis.</summary>
    public string TimeZone { get; init; } = "UTC";
    public List<ForecastSeries> Series { get; init; } = [];
}

public class ForecastSeries
{
    public required string Title { get; init; }
    /// <summary>Fixed colour slot (1-8) for this source.</summary>
    public required int ColorSlot { get; init; }
    /// <summary>When this forecast was fetched (Unix ms).</summary>
    public required long FetchedAt { get; init; }
    public required List<ForecastPoint> Points { get; init; }
}

/// <summary>
/// One forecast step. T is the target time in Unix ms. Precipitation is the total over the
/// IntervalHours ending at T (1 for hourly steps, 6 for MET Norway's later steps).
/// </summary>
public record ForecastPoint(long T, double Temperature, int? Humidity, double Wind, double Precipitation, int IntervalHours);

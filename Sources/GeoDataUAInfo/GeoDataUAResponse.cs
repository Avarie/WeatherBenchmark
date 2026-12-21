namespace WeatherBenchmark.Sources.GeoDataUAInfo;

// The answer of GET https://geodataua.info/api/weather/hourly (schema GetHourlyForecastResponse
// in https://geodataua.info/swagger/v1/swagger.json). Only the fields the source uses.

public class GeoDataUAHourlyResponse
{
    public List<GeoDataUAForecast>? Forecasts { get; set; }
}

/// <summary>One hour (WeatherForecastDto). The API gives most values as whole numbers.</summary>
public class GeoDataUAForecast
{
    /// <summary>Kyiv local time, without an offset, e.g. "2026-04-09T18:00:00".</summary>
    public DateTime LocalTime { get; set; }

    /// <summary>°C</summary>
    public double? Temperature { get; set; }

    /// <summary>%</summary>
    public double? Humidity { get; set; }

    /// <summary>hPa</summary>
    public double? Pressure { get; set; }

    /// <summary>Degrees, 0–360.</summary>
    public double? WindDirection { get; set; }

    /// <summary>m/s</summary>
    public double? WindSpeedMS { get; set; }

    /// <summary>m/s</summary>
    public double? WindGust { get; set; }

    /// <summary>mm</summary>
    public double? Precipitation { get; set; }

    /// <summary>English text, e.g. "partly cloudy".</summary>
    public string? WeatherText { get; set; }
}

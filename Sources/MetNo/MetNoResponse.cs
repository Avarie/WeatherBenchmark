using System.Text.Json.Serialization;

namespace WeatherBenchmark.Sources.MetNo;

// The parts of MET Norway's locationforecast/2.0/compact response that are used.
// Read with JsonNamingPolicy.SnakeCaseLower; names with digits need [JsonPropertyName].

public class MetNoResponse
{
    public MetNoProperties? Properties { get; set; }
}

public class MetNoProperties
{
    public List<MetNoTimeStep> Timeseries { get; set; } = [];
}

public class MetNoTimeStep
{
    /// <summary>UTC ("2026-12-20T17:00:00Z").</summary>
    public DateTime Time { get; set; }
    public MetNoData? Data { get; set; }
}

public class MetNoData
{
    public MetNoInstant? Instant { get; set; }

    /// <summary>The hour that starts at <see cref="MetNoTimeStep.Time"/>.</summary>
    [JsonPropertyName("next_1_hours")]
    public MetNoPeriod? Next1Hours { get; set; }

    /// <summary>The 6 hours that start at <see cref="MetNoTimeStep.Time"/>.</summary>
    [JsonPropertyName("next_6_hours")]
    public MetNoPeriod? Next6Hours { get; set; }
}

public class MetNoInstant
{
    public MetNoInstantDetails? Details { get; set; }
}

public class MetNoInstantDetails
{
    public double? AirTemperature { get; set; }
    public double? RelativeHumidity { get; set; }
    public double? WindSpeed { get; set; }
    public double? WindFromDirection { get; set; }
    public double? AirPressureAtSeaLevel { get; set; }
    public double? CloudAreaFraction { get; set; }
}

public class MetNoPeriod
{
    public MetNoSummary? Summary { get; set; }
    public MetNoPeriodDetails? Details { get; set; }
}

public class MetNoSummary
{
    /// <summary>e.g. "cloudy", "partlycloudy_day", "lightrainshowers_night".</summary>
    public string? SymbolCode { get; set; }
}

public class MetNoPeriodDetails
{
    public double? PrecipitationAmount { get; set; }
}

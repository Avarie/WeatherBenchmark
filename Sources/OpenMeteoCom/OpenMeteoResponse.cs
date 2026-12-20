using System.Text.Json.Serialization;

namespace WeatherBenchmark.Sources.OpenMeteoCom;

// Mirrors the JSON of /v1/forecast. It is read with JsonNamingPolicy.SnakeCaseLower
// (see OpenMeteoSource); that policy does not put "_" before digits, so names like
// temperature_2m need an explicit [JsonPropertyName].
// Numbers are double (not float) so values like 6.1 are stored as 6.1 and not
// 6.099999904632568 after conversion to WeatherRecord.
public class OpenMeteoResponse
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double GenerationtimeMs { get; set; }
    public int UtcOffsetSeconds { get; set; }
    public string Timezone { get; set; } = "";
    public string TimezoneAbbreviation { get; set; } = "";
    public double Elevation { get; set; }
    public CurrentUnits? CurrentUnits { get; set; }
    public Current? Current { get; set; }
    public HourlyUnits? HourlyUnits { get; set; }
    public Hourly? Hourly { get; set; }
}

public class CurrentUnits
{
    public string Time { get; set; } = "";
    public string Interval { get; set; } = "";

    [JsonPropertyName("temperature_2m")]
    public string Temperature2m { get; set; } = "";

    [JsonPropertyName("relative_humidity_2m")]
    public string RelativeHumidity2m { get; set; } = "";

    public string Precipitation { get; set; } = "";

    [JsonPropertyName("wind_speed_10m")]
    public string WindSpeed10m { get; set; } = "";
}

public class Current
{
    public string Time { get; set; } = "";

    /// <summary>Length of the period the values cover, in seconds (900 = 15 min).</summary>
    public int Interval { get; set; }

    [JsonPropertyName("temperature_2m")]
    public double Temperature2m { get; set; }

    [JsonPropertyName("relative_humidity_2m")]
    public int? RelativeHumidity2m { get; set; }

    public double Precipitation { get; set; }

    [JsonPropertyName("wind_speed_10m")]
    public double WindSpeed10m { get; set; }
}

public class HourlyUnits
{
    public string Time { get; set; } = "";

    [JsonPropertyName("temperature_2m")]
    public string Temperature2m { get; set; } = "";

    [JsonPropertyName("relative_humidity_2m")]
    public string RelativeHumidity2m { get; set; } = "";

    public string Precipitation { get; set; } = "";

    [JsonPropertyName("wind_speed_10m")]
    public string WindSpeed10m { get; set; } = "";
}

// Array items are nullable: Open-Meteo returns null for hours beyond the model's range.
public class Hourly
{
    public string[] Time { get; set; } = [];

    [JsonPropertyName("temperature_2m")]
    public double?[] Temperature2m { get; set; } = [];

    [JsonPropertyName("relative_humidity_2m")]
    public int?[] RelativeHumidity2m { get; set; } = [];

    public double?[] Precipitation { get; set; } = [];

    [JsonPropertyName("wind_speed_10m")]
    public double?[] WindSpeed10m { get; set; } = [];
}

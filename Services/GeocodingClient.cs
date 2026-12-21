using System.Globalization;
using System.Text.Json;

namespace WeatherBenchmark.Services;

/// <summary>A place found by name: what the location form needs (name, country code, coordinates, time zone) plus where it is.</summary>
public sealed record PlaceResult(
    string Name,
    string? Region,
    string? Country,
    string? CountryCode,
    double Latitude,
    double Longitude,
    string? TimeZone,
    int? Population);

/// <summary>
/// Finds places by name with the Open-Meteo Geocoding API (https://open-meteo.com/en/docs/geocoding-api),
/// no API key needed. Location data is based on GeoNames.
/// </summary>
public sealed class GeocodingClient
{
    public const string API_URL = "https://geocoding-api.open-meteo.com/v1/search";

    /// <summary>The API returns nothing for shorter names.</summary>
    public const int MinNameLength = 2;
    public const int MaxNameLength = 100;

    private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly JsonSerializerOptions SnakeCaseJson = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Up to <paramref name="count"/> places whose name starts with <paramref name="name"/>, most relevant first; empty when none match.</summary>
    public async Task<IReadOnlyList<PlaceResult>> SearchAsync(string name, int count = 10, CancellationToken cancellationToken = default)
    {
        var url = string.Create(CultureInfo.InvariantCulture,
            $"{API_URL}?name={Uri.EscapeDataString(name.Trim())}&count={Math.Clamp(count, 1, 100)}&language=en&format=json");

        using var response = await HttpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var content = await JsonSerializer.DeserializeAsync<GeocodingResponse>(stream, SnakeCaseJson, cancellationToken);

        // No "results" at all when nothing matches.
        return (content?.Results ?? [])
            .Where(r => !string.IsNullOrEmpty(r.Name) && r.Latitude is not null && r.Longitude is not null)
            .Select(r => new PlaceResult(
                r.Name!,
                string.IsNullOrEmpty(r.Admin1) ? null : r.Admin1,
                r.Country,
                string.IsNullOrEmpty(r.CountryCode) ? null : r.CountryCode.ToUpperInvariant(),
                r.Latitude!.Value,
                r.Longitude!.Value,
                r.Timezone,
                r.Population))
            .ToList();
    }

    private sealed class GeocodingResponse
    {
        public List<GeocodingResult>? Results { get; set; }
    }

    // Any field may be missing ("Empty fields are not returned").
    private sealed class GeocodingResult
    {
        public string? Name { get; set; }
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public string? Country { get; set; }
        /// <summary>ISO 3166-1 alpha-2, e.g. "UA" (JSON: country_code).</summary>
        public string? CountryCode { get; set; }
        public string? Admin1 { get; set; }
        public string? Timezone { get; set; }
        public int? Population { get; set; }
    }
}

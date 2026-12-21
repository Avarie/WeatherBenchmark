using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using WeatherBenchmark.Models;

namespace WeatherBenchmark.Sources.GeoDataUAInfo;

/// <summary>
/// Hourly forecasts for Ukrainian cities from GeoData UA (https://geodataua.info/weather), based on
/// the Finnish Meteorological Institute's model (refreshed every 3 hours, up to 10 days ahead).
/// Forecast only. Needs an API key (Admin page → API keys), sent in the X-API-Key header.
/// The API finds places by GeoData city ID, not coordinates: kept in Location.SourceLocationIds["GeoDataUA"],
/// found from the city name when the location is saved (<see cref="FindLocationIdAsync"/>).
/// API reference: https://geodataua.info/swagger (GET /api/weather/hourly).
/// </summary>
public partial class GeoDataUASource(IApiKeyProvider apiKeys) : WeatherSourceBase, IWeatherForecastSource
{
    public override string API_URL => "https://geodataua.info/api/weather";
    public override string Title => "GeoData UA";
    public override WeatherSource Source => WeatherSource.GeoDataUA;

    public override int MaxCallsPerDay => 25;
    public override string[] SupportedCountries => ["UA"];
    public override bool RequiresApiKey => true;
    public override bool UsesLocationIds => true;

    /// <summary>The public site: a weather page per city, /pogoda/&lt;name&gt;, shows the city ID.</summary>
    private const string SiteUrl = "https://geodataua.info";

    /// <summary>
    /// Прогноз по годинам на 1–10 днів з детальними параметрами
    /// </summary>
    public int DaysDepth => 9; // set 9 as last day contains zeroes. 

    /// <summary>The API's times are Kyiv local time, without an offset.</summary>
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    // camelCase names ("localTime", "windSpeedMS"), matched without regard to case.
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    protected override JsonSerializerOptions JsonOptions => WebJson;

    /// <summary>
    /// Returns one Forecast record per hour from now to <see cref="DaysDepth"/> days ahead (as far as the API gives).
    /// Precipitation: the amount over the hour ending at TargetTimeUtc (interval 1), like the other sources.
    /// </summary>
    public async Task<List<WeatherRecord>> GetForecastAsync(Location location)
    {
        var cityId = LocationId(location) ?? throw new InvalidOperationException($"{location.Name} has no {Title} city ID.");
        var apiKey = await apiKeys.GetApiKeyAsync(Source)
            ?? throw new InvalidOperationException($"No API key is set for {Title} (Admin page, API keys).");

        var fetchedAtUtc = DateTime.UtcNow;
        var fromKyiv = TimeZoneInfo.ConvertTimeFromUtc(fetchedAtUtc, Kyiv);

        // from/to are Kyiv local times, like the answer's (the API's default range is only 3 days).
        var url = string.Create(CultureInfo.InvariantCulture,
            $"{API_URL}/hourly?cityId={Uri.EscapeDataString(cityId)}&from={fromKyiv:yyyy-MM-ddTHH:00:00}&to={fromKyiv.AddDays(DaysDepth):yyyy-MM-ddTHH:00:00}");

        var response = await GetJsonAsync<GeoDataUAHourlyResponse>(url, new Dictionary<string, string> { ["X-API-Key"] = apiKey });

        return ToRecords(Required(response.Forecasts, "hourly forecast"), location, fetchedAtUtc);
    }

    /// <summary>
    /// The GeoData city ID, from the city's public weather page: /pogoda/&lt;English name&gt; (e.g. /pogoda/kharkiv)
    /// shows it in its API example ("cityId=24550"). No API key and no API call: the daily limit is kept for forecasts.
    /// Null when there is no such page (the site has pages for about 250 larger cities) or it names no single ID:
    /// then the source skips the location.
    /// </summary>
    public override async Task<string?> FindLocationIdAsync(Location location, CancellationToken cancellationToken = default)
    {
        if (!this.CoversCountry(location) || PageName(location.Name) is not { Length: > 0 } pageName)
            return null;

        var page = await GetTextOrNullAsync($"{SiteUrl}/pogoda/{pageName}", cancellationToken: cancellationToken);
        if (page is null)
            return null;

        var ids = CityIdOnPage().Matches(page).Select(m => m.Groups[1].Value).Distinct().ToList();
        return ids.Count == 1 ? ids[0] : null;
    }

    /// <summary>
    /// GET /api/Regions (the address directory's 27 regions) with the key: a small request that checks the key
    /// without using a weather call. The API answers 400 without a key and an error status for a wrong one.
    /// </summary>
    public override async Task CheckApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        using var _ = await GetAsync($"{SiteUrl}/api/Regions", new Dictionary<string, string> { ["X-API-Key"] = apiKey }, cancellationToken);
    }

    /// <summary>"Kharkiv" → "kharkiv", "Kryvyi Rih" → "kryvyi-rih", "Kam'yanske" → "kamyanske": how the site names its city pages.</summary>
    private static string PageName(string name)
    {
        var withoutApostrophes = new string(name.Trim().ToLowerInvariant().Where(c => c is not ('\'' or '’' or 'ʼ' or '`')).ToArray());
        return Regex.Replace(withoutApostrophes, "[^a-z0-9]+", "-").Trim('-');
    }

    [GeneratedRegex(@"cityId=(\d+)")]
    private static partial Regex CityIdOnPage();

    /// <summary>The API's hours as Forecast records: future hours only, in time order, times in UTC.</summary>
    private List<WeatherRecord> ToRecords(IEnumerable<GeoDataUAForecast> forecasts, Location location, DateTime fetchedAtUtc)
    {
        var records = new List<WeatherRecord>();
        DateTime? previousUtc = null;

        foreach (var hour in forecasts.OrderBy(f => f.LocalTime))
        {
            if (ToUtc(hour.LocalTime, previousUtc) is not { } targetTimeUtc)
                continue;
            previousUtc = targetTimeUtc;

            if (IsPast(targetTimeUtc, fetchedAtUtc))
                continue; // hours already past are not forecasts

            // weatherCode is an FMI SmartSymbol code, not WMO (WeatherRecord.WeatherCode): only the text is kept.
            records.Add(Forecast(location, fetchedAtUtc, targetTimeUtc, intervalHours: 1, new WeatherRecord
            {
                TemperatureC = Required(hour.Temperature, "temperature"),
                WindSpeedMs = Required(hour.WindSpeedMS, "wind speed"),
                PrecipitationMm = Required(hour.Precipitation, "precipitation"),
                WindGustMs = hour.WindGust,
                WindDirectionDeg = WindDirection(hour.WindDirection),
                HumidityPercent = Percent(hour.Humidity),
                PressureHpa = hour.Pressure,
                ConditionText = hour.WeatherText?.Trim() is { Length: > 0 } text ? text[..Math.Min(text.Length, 150)] : null, // column: 150
            }));
        }

        return records;
    }

    /// <summary>
    /// A Kyiv local time as UTC; null for a time that doesn't exist there (the hour skipped when clocks go forward).
    /// The hour repeated when clocks go back is read as the first one (summer time) unless that is not after
    /// <paramref name="previousUtc"/>, so the two hours get two different UTC times.
    /// </summary>
    private static DateTime? ToUtc(DateTime localTime, DateTime? previousUtc)
    {
        var local = DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified);
        if (Kyiv.IsInvalidTime(local))
            return null;
        if (!Kyiv.IsAmbiguousTime(local))
            return TimeZoneInfo.ConvertTimeToUtc(local, Kyiv);

        var candidates = Kyiv.GetAmbiguousTimeOffsets(local)
            .Select(offset => DateTime.SpecifyKind(local - offset, DateTimeKind.Utc))
            .Order()
            .ToList();
        return candidates.FirstOrDefault(utc => previousUtc is null || utc > previousUtc, candidates[^1]);
    }
}

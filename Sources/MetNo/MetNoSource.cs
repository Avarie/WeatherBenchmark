using WeatherBenchmark.Models;

namespace WeatherBenchmark.Sources.MetNo;

/// <summary>
/// Current weather and forecasts from MET Norway (api.met.no), free, no API key.
/// Terms of service (https://api.met.no/doc/TermsOfService): every request must send a
/// User-Agent naming the app and a contact (email or website), and coordinates must have
/// at most 4 decimals. Set the User-Agent in appsettings → MetNo:UserAgent.
/// </summary>
public class MetNoSource : WeatherSourceBase, IWeatherCurrentSource, IWeatherForecastSource
{
    public override string API_URL => "https://api.met.no/weatherapi/locationforecast/2.0/compact";
    public override string Title => "MET Norway";
    public override WeatherSource Source => WeatherSource.MetNo;

    /// <summary>
    /// How far MET's forecast reaches: hourly for about 2.5 days, then every 6 hours to about
    /// 9.5 days. Informational: MET always returns its full range.
    /// </summary>
    public int DaysDepth => 9;

    private readonly string _userAgent;

    public MetNoSource(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            throw new ArgumentException("MET Norway requires a User-Agent that identifies the app.", nameof(userAgent));
        _userAgent = userAgent;
    }

    /// <summary>MET's terms: every request identifies the app.</summary>
    protected override void ConfigureRequest(HttpRequestMessage request) =>
        request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);

    /// <summary>
    /// Returns an Actual record for the current hour: MET's model values for that hour
    /// (not a station measurement), like Open-Meteo's current conditions.
    /// </summary>
    public async Task<WeatherRecord> GetCurrentConditionsAsync(Location location)
    {
        var fetchedAtUtc = DateTime.UtcNow;
        var steps = await FetchAsync(location);

        // The hour that is in progress: the last step that has started, else the first one.
        var step = Required(steps.LastOrDefault(s => s.Time <= fetchedAtUtc) ?? steps.FirstOrDefault(), "time steps");

        var now = Required(step.Data?.Instant?.Details, "values for the current hour");
        var nextHour = step.Data?.Next1Hours;

        // Precipitation is the amount for the hour starting at the target time: interval 1.
        return Actual(location, fetchedAtUtc, step.Time, intervalHours: 1, new WeatherRecord
        {
            TemperatureC = Required(now.AirTemperature, "temperature"),
            WindSpeedMs = Required(now.WindSpeed, "wind speed"),
            PrecipitationMm = Required(nextHour?.Details?.PrecipitationAmount, "precipitation for the current hour"),
            HumidityPercent = Percent(now.RelativeHumidity),
            WindDirectionDeg = WindDirection(now.WindFromDirection),
            PressureHpa = now.AirPressureAtSeaLevel,
            CloudCoverPercent = Percent(now.CloudAreaFraction),
            ConditionText = Describe(nextHour?.Summary?.SymbolCode),
        });
    }

    /// <summary>
    /// Returns one Forecast record per MET time step from now on: hourly for about 2.5 days,
    /// then every 6 hours (IntervalHours 6).
    /// Precipitation follows the same rule as Open-Meteo's hourly forecast, so the two compare
    /// hour for hour: the amount over the period ENDING at TargetTimeUtc. MET gives it per
    /// period starting at each step, so a record takes it from the step before.
    /// </summary>
    public async Task<List<WeatherRecord>> GetForecastAsync(Location location)
    {
        var fetchedAtUtc = DateTime.UtcNow;
        var steps = await FetchAsync(location);

        var records = new List<WeatherRecord>();
        for (var i = 1; i < steps.Count; i++)
        {
            var step = steps[i];
            if (IsPast(step.Time, fetchedAtUtc))
                continue; // hours already past are not forecasts

            // The period ending at this step: the previous step's next 1 or 6 hours.
            var previous = steps[i - 1];
            var gapHours = (int)Math.Round((step.Time - previous.Time).TotalHours);
            var period = gapHours switch
            {
                1 => previous.Data?.Next1Hours,
                6 => previous.Data?.Next6Hours,
                _ => null,
            };

            if (step.Data?.Instant?.Details is not { AirTemperature: { } temperature, WindSpeed: { } windSpeed } details ||
                period?.Details?.PrecipitationAmount is not { } precipitation)
                continue; // incomplete step (e.g. the very end of MET's range)

            // Precipitation covers the gapHours (1 or 6) ending at this step.
            records.Add(Forecast(location, fetchedAtUtc, step.Time, intervalHours: gapHours, new WeatherRecord
            {
                TemperatureC = temperature,
                WindSpeedMs = windSpeed,
                PrecipitationMm = precipitation,
                HumidityPercent = Percent(details.RelativeHumidity),
                WindDirectionDeg = WindDirection(details.WindFromDirection),
                PressureHpa = details.AirPressureAtSeaLevel,
                CloudCoverPercent = Percent(details.CloudAreaFraction),
                ConditionText = Describe(period.Summary?.SymbolCode),
            }));
        }

        return records;
    }

    /// <summary>Calls the API and returns the time steps, with times in UTC.</summary>
    private async Task<List<MetNoTimeStep>> FetchAsync(Location location)
    {
        // At most 4 decimals (MET's terms).
        var url = $"{API_URL}?lat={Coordinate(location.Latitude, decimals: 4)}&lon={Coordinate(location.Longitude, decimals: 4)}";

        var data = await GetJsonAsync<MetNoResponse>(url);

        var steps = data.Properties?.Timeseries ?? [];
        foreach (var step in steps)
            step.Time = DateTime.SpecifyKind(step.Time.ToUniversalTime(), DateTimeKind.Utc);
        return steps.OrderBy(s => s.Time).ToList();
    }

    // Words that MET symbol codes are glued from, longest first ("lightrainshowers" → "light rain showers").
    private static readonly string[] SymbolWords =
        ["partly", "cloudy", "clear", "showers", "thunder", "light", "heavy", "sleet", "rain", "snow", "fair", "fog", "sky", "and"];

    /// <summary>"lightrainshowers_night" → "light rain showers"; unknown codes are kept as they are.</summary>
    private static string? Describe(string? symbolCode)
    {
        if (string.IsNullOrEmpty(symbolCode))
            return null;

        var code = symbolCode.Split('_')[0]; // drop _day / _night / _polartwilight
        var words = new List<string>();
        var i = 0;
        while (i < code.Length)
        {
            var word = SymbolWords.FirstOrDefault(w => code.AsSpan(i).StartsWith(w, StringComparison.Ordinal));
            if (word is null)
                return code; // not made of known words: show the code itself
            words.Add(word);
            i += word.Length;
        }
        return string.Join(' ', words);
    }
}

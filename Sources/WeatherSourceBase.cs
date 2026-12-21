using System.Globalization;
using System.Text.Json;
using WeatherBenchmark.Models;

namespace WeatherBenchmark.Sources;

/// <summary>
/// What every weather source needs to call its API: one shared HttpClient, JSON options and
/// a GET-and-read-JSON helper. A source derives from this, adds IWeatherCurrentSource and/or
/// IWeatherForecastSource, and keeps only its own URL, parameters and mapping.
/// </summary>
public abstract class WeatherSourceBase : IWeatherSource
{
    /// <summary>
    /// Some APIs allow only so many calls per day. The jobs count the calls sent (in Settings)
    /// and skip the rest of the day once this is reached. Default: 0, no limit.
    /// </summary>
    public virtual int MaxCallsPerDay => 0;

    /// <summary>
    /// Some APIs cover only some countries: the jobs check the location's country before calling.
    /// ISO 3166-1 alpha-2 codes, as in Location.CountryCode. Default: empty, every country.
    /// </summary>
    public virtual string[] SupportedCountries => [];

    /// <summary>True when the API needs a key set on the Admin page. Default: false.</summary>
    public virtual bool RequiresApiKey => false;

    /// <summary>True when the API finds places by its own ID (Location.SourceLocationIds). Default: false, by coordinates.</summary>
    public virtual bool UsesLocationIds => false;

    /// <summary>
    /// The location's country is covered and, when the source <see cref="UsesLocationIds"/>, the location has its ID.
    /// A source that needs more from the location adds its own checks.
    /// </summary>
    public virtual bool Supports(Location location) =>
        this.CoversCountry(location) && (!UsesLocationIds || LocationId(location) is not null);

    /// <summary>Default: no lookup (null). A source that <see cref="UsesLocationIds"/> overrides it.</summary>
    public virtual Task<string?> FindLocationIdAsync(Location location, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    /// <summary>Default: not supported. A source that <see cref="RequiresApiKey"/> overrides it.</summary>
    public virtual Task CheckApiKeyAsync(string apiKey, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException($"{Title} doesn't use an API key.");

    /// <summary>This source's ID for <paramref name="location"/> (Location.SourceLocationIds), or null.</summary>
    protected string? LocationId(Location location) => location.GetSourceLocationId(Source);

    // One client for all sources: creating an HttpClient per call can exhaust sockets.
    private static readonly HttpClient HttpClient = new();

    // Created once and reused: JsonSerializerOptions caches how to read each type, and a new
    // instance per call would redo that work every time.
    private static readonly JsonSerializerOptions SnakeCaseJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public abstract string API_URL { get; }
    public abstract string Title { get; }
    public abstract WeatherSource Source { get; }

    /// <summary>How the API's JSON is read. Default: snake_case names (e.g. "air_temperature").</summary>
    protected virtual JsonSerializerOptions JsonOptions => SnakeCaseJson;

    /// <summary>Adds what the API needs to every request, e.g. a User-Agent. Default: nothing.</summary>
    protected virtual void ConfigureRequest(HttpRequestMessage request) { }

    /// <summary>Name used in logs.</summary>
    public override string ToString() => Title;

    /// <summary>
    /// A latitude or longitude for a URL: always with a dot ("49.9935"), whatever the server's
    /// culture (uk-UA would write "49,9935"). <paramref name="decimals"/>: round first, for APIs
    /// that limit them (e.g. MET Norway: at most 4).
    /// </summary>
    protected static string Coordinate(double value, int? decimals = null) =>
        (decimals is { } places ? Math.Round(value, places) : value).ToString(CultureInfo.InvariantCulture);

    // ---------- values ----------
    // WeatherRecord stores some values as whole numbers; APIs often give them with decimals.

    /// <summary>
    /// A percentage (humidity, cloud cover) as a whole number from 0 to 100: 98.6 → 99.
    /// Null (the API doesn't give it) stays null.
    /// </summary>
    protected static int? Percent(double? value) =>
        value is { } v ? (int)Math.Clamp(Math.Round(v), 0, 100) : null;

    /// <summary>
    /// A wind direction in whole degrees from 0 to 359: 359.6 → 0, -10 → 350.
    /// Null (the API doesn't give it) stays null.
    /// </summary>
    protected static int? WindDirection(double? degrees) =>
        degrees is { } d ? ((int)Math.Round(d) % 360 + 360) % 360 : null;

    // ---------- records ----------
    // A source sets the weather values (temperature, wind, ...) in a new WeatherRecord and passes it
    // to Actual or Forecast, which fill in the fields every source sets the same way.

    /// <summary>Current conditions: <paramref name="values"/> with the common fields filled in (lead time 0).</summary>
    /// <param name="intervalHours">The period the values cover, e.g. precipitation (0 for a 15-minute value).</param>
    protected WeatherRecord Actual(Location location, DateTime fetchedAtUtc, DateTime targetTimeUtc, int intervalHours, WeatherRecord values) =>
        Fill(values, WeatherRecordType.Actual, location, fetchedAtUtc, targetTimeUtc, intervalHours, leadTimeHours: 0);

    /// <summary>
    /// A forecast for <paramref name="targetTimeUtc"/>: <paramref name="values"/> with the common
    /// fields filled in. Lead time: whole hours from the fetch to the target time, rounded up.
    /// </summary>
    /// <param name="intervalHours">The period ending at the target time that totals such as precipitation cover.</param>
    protected WeatherRecord Forecast(Location location, DateTime fetchedAtUtc, DateTime targetTimeUtc, int intervalHours, WeatherRecord values) =>
        Fill(values, WeatherRecordType.Forecast, location, fetchedAtUtc, targetTimeUtc, intervalHours,
            leadTimeHours: (int)Math.Ceiling((targetTimeUtc - fetchedAtUtc).TotalHours));

    /// <summary>True when the target time is before the fetch: such hours are not forecasts and are skipped.</summary>
    protected static bool IsPast(DateTime targetTimeUtc, DateTime fetchedAtUtc) => targetTimeUtc < fetchedAtUtc;

    private WeatherRecord Fill(WeatherRecord record, WeatherRecordType type, Location location,
        DateTime fetchedAtUtc, DateTime targetTimeUtc, int intervalHours, int leadTimeHours)
    {
        record.LocationId = location.Id;
        record.Source = Source;
        record.RecordType = type;
        record.FetchedAtUtc = fetchedAtUtc;
        record.TargetTimeUtc = targetTimeUtc;
        record.IntervalHours = intervalHours;
        record.LeadTimeHours = leadTimeHours;
        return record;
    }

    /// <summary>
    /// GETs <paramref name="url"/> and reads the JSON answer as <typeparamref name="T"/>.
    /// Throws on an error status (e.g. 429, 500), so the Hangfire job is retried.
    /// </summary>
    /// <param name="headers">Headers for this request only, e.g. an API key; added after <see cref="ConfigureRequest"/>.</param>
    protected async Task<T> GetJsonAsync<T>(string url, IReadOnlyDictionary<string, string>? headers = null,
        CancellationToken cancellationToken = default) where T : class
    {
        using var response = await GetAsync(url, headers, cancellationToken);

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        return Required(await JsonSerializer.DeserializeAsync<T>(body, JsonOptions, cancellationToken), "content");
    }

    /// <summary>
    /// GETs <paramref name="url"/> and returns the answer as text (e.g. a web page), or null when it is
    /// not found (404). Throws on any other error status.
    /// </summary>
    protected async Task<string?> GetTextOrNullAsync(string url, IReadOnlyDictionary<string, string>? headers = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await GetAsync(url, headers, cancellationToken);
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>
    /// GETs <paramref name="url"/>; the caller disposes the response. Throws HttpRequestException on an error
    /// status, with the status and the start of the API's answer (often says why: "invalid key", ...).
    /// </summary>
    protected async Task<HttpResponseMessage> GetAsync(string url, IReadOnlyDictionary<string, string>? headers = null,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        ConfigureRequest(request);
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            request.Headers.TryAddWithoutValidation(name, value);

        var response = await HttpClient.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode)
            return response;

        using (response)
        {
            var answer = await response.Content.ReadAsStringAsync(cancellationToken);
            if (answer.Length > 300)
                answer = answer[..300] + "…";
            throw new HttpRequestException(
                $"{Title}: HTTP {(int)response.StatusCode} ({response.ReasonPhrase}){(answer.Length > 0 ? ": " + answer : "")}",
                inner: null, response.StatusCode);
        }
    }

    // ---------- missing data ----------
    // An answer without a value the source needs is an error (so the Hangfire job is retried),
    // reported the same way by every source: "<Title> response has no <what>."

    /// <summary>The value, or an error when the API's answer doesn't have it.</summary>
    /// <param name="what">What is missing, for the message, e.g. "temperature".</param>
    protected T Required<T>(T? value, string what) where T : class =>
        value ?? throw MissingData(what);

    /// <inheritdoc cref="Required{T}(T, string)"/>
    protected T Required<T>(T? value, string what) where T : struct =>
        value ?? throw MissingData(what);

    /// <summary>The error for an answer without <paramref name="what"/>: "MET Norway response has no temperature."</summary>
    protected InvalidDataException MissingData(string what) => new($"{Title} response has no {what}.");
}

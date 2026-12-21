using WeatherBenchmark.Models;

namespace WeatherBenchmark.Sources
{
    /// <summary>
    /// A weather source. Register every source once, as IWeatherSource (Program.cs). What it can
    /// deliver is the interfaces it also implements, and not every source has both:
    /// <see cref="IWeatherCurrentSource"/> for current conditions, <see cref="IWeatherForecastSource"/>
    /// for forecasts. The jobs check for these and use only the sources that support them.
    /// </summary>
    public interface IWeatherSource
    {
        public string API_URL { get; }

        /// <summary>Name shown to people, e.g. on the front page.</summary>
        public string Title { get; }

        /// <summary>Which source this is; the jobs use it to find the source again.</summary>
        public WeatherSource Source { get; }

        /// <summary>
        /// How many API calls the jobs may send per UTC day; 0 means no limit. The jobs count the
        /// calls (Settings, "ApiCalls:&lt;source&gt;") and skip the rest of the day once it is reached.
        /// </summary>
        public int MaxCallsPerDay { get; }

        /// <summary>
        /// ISO 3166-1 alpha-2 codes (e.g. "UA"), as in <see cref="Location.CountryCode"/>, of the countries
        /// the API covers. Empty means every country. The jobs skip locations in other countries.
        /// </summary>
        public string[] SupportedCountries { get; }

        /// <summary>
        /// True when the API needs a key, set on the Admin page (API keys). Only these sources are
        /// listed there, and the jobs skip them while no key is set.
        /// </summary>
        public bool RequiresApiKey { get; }

        /// <summary>
        /// True when the API finds places by its own ID, not by coordinates. The ID is kept in
        /// <see cref="Location.SourceLocationIds"/>: found by <see cref="FindLocationIdAsync"/> when the
        /// location is saved (AdminController.SaveLocation); there is no field for it on the form.
        /// </summary>
        public bool UsesLocationIds { get; }

        /// <summary>
        /// True when the source can give weather for <paramref name="location"/>: its country is covered
        /// (<see cref="CoversCountry"/>) and, for a source that <see cref="UsesLocationIds"/>, the location
        /// has its ID. The jobs skip the other locations.
        /// </summary>
        public bool Supports(Location location);

        /// <summary>
        /// This source's ID for <paramref name="location"/> (from its name, country, coordinates), or null
        /// when none is found. Only for sources that <see cref="UsesLocationIds"/>; the others return null.
        /// Throws when the lookup itself fails (e.g. the site is down).
        /// </summary>
        public Task<string?> FindLocationIdAsync(Location location, CancellationToken cancellationToken = default);

        /// <summary>
        /// Admin page → API keys → Check: one simple request with <paramref name="apiKey"/>. Returns when the
        /// API accepts it; throws HttpRequestException (with the status) when it doesn't.
        /// Only for sources that <see cref="RequiresApiKey"/>.
        /// </summary>
        public Task CheckApiKeyAsync(string apiKey, CancellationToken cancellationToken = default);
    }

    public static class WeatherSourceExtensions
    {
        /// <summary>True when the location's country is in the source's SupportedCountries, or that is empty (every country).</summary>
        public static bool CoversCountry(this IWeatherSource source, Location location) =>
            source.SupportedCountries.Length == 0 ||
            source.SupportedCountries.Contains(location.CountryCode, StringComparer.OrdinalIgnoreCase);
    }
}

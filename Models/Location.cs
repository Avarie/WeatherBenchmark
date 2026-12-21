using System.ComponentModel.DataAnnotations;

namespace WeatherBenchmark.Models
{
    public class Location
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string Name { get; set; } = string.Empty; // Напр. "Kharkiv"

        /// <summary>
        /// ISO 3166-1 alpha-2 code in capitals, e.g. "UA"; empty when not known. Sources that cover only
        /// some countries (IWeatherSource.SupportedCountries) skip locations in other ones, and with none.
        /// </summary>
        [MaxLength(2)]
        public string CountryCode { get; set; } = string.Empty;

        /// <summary>
        /// The country's full English name, e.g. "Ukraine", for APIs or pages that need the name, not the code;
        /// empty when not known. Filled in by "Find a city" (Open-Meteo Geocoding).
        /// </summary>
        [MaxLength(100)]
        public string CountryName { get; set; } = string.Empty;

        /// <summary>
        /// This place's own ID at sources whose API finds places by ID, not coordinates
        /// (IWeatherSource.UsesLocationIds), e.g. { "GeoDataUA": "24550" }. Key: the WeatherSource name.
        /// Stored as JSON (WeatherBenchmarkDbContext). Found when the location is saved
        /// (IWeatherSource.FindLocationIdAsync), on every save; not edited by hand.
        /// </summary>
        public Dictionary<string, string> SourceLocationIds { get; set; } = [];

        /// <summary>This place's ID at <paramref name="source"/>, or null when it has none.</summary>
        public string? GetSourceLocationId(WeatherSource source) =>
            SourceLocationIds.TryGetValue(source.ToString(), out var id) && !string.IsNullOrWhiteSpace(id) ? id : null;

        public double Latitude { get; set; }
        public double Longitude { get; set; }

        [Required, MaxLength(64)]
        public string TimeZoneId { get; set; } = "Europe/Kyiv"; // IANA формат

        public bool IsActive { get; set; } = true;
    }
}

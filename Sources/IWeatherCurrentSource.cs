using WeatherBenchmark.Models;

namespace WeatherBenchmark.Sources
{
    /// <summary>A source that provides current conditions (collected hourly by CurrentConditionsJob).</summary>
    public interface IWeatherCurrentSource : IWeatherSource
    {
        public Task<WeatherRecord> GetCurrentConditionsAsync(Location location);
    }
}

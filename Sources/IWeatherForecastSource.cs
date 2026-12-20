using WeatherBenchmark.Models;

namespace WeatherBenchmark.Sources
{
    /// <summary>A source that provides forecasts (collected daily by ForecastJob).</summary>
    public interface IWeatherForecastSource : IWeatherSource
    {
        public int DaysDepth { get; }
        public Task<List<WeatherRecord>> GetForecastAsync(Location location);
    }
}

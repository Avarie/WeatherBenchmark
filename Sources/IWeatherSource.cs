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
    }
}

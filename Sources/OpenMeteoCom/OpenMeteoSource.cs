using System.Globalization;
using WeatherBenchmark.Models;

namespace WeatherBenchmark.Sources.OpenMeteoCom
{
    public class OpenMeteoSource : WeatherSourceBase, IWeatherForecastSource, IWeatherCurrentSource
    {
        public override string API_URL => "https://api.open-meteo.com/v1/forecast";
        public int DaysDepth => 16;
        private const string Variables = "temperature_2m,relative_humidity_2m,precipitation,wind_speed_10m";

        private const string TimeFormat = "yyyy-MM-dd'T'HH:mm";

        public override WeatherSource Source { get; }
        public override string Title { get; }
        private readonly string _model;

        public OpenMeteoSource(WeatherSource source = WeatherSource.OpenMeteoEcmwf)
        {
            // Pin the model so the data matches the Source written to each record
            // (without "models" Open-Meteo blends several models: "best match").
            (_model, Title) = source switch
            {
                WeatherSource.OpenMeteoEcmwf => ("ecmwf_ifs025", "Open-Meteo (EU model)"),
                WeatherSource.OpenMeteoGfs => ("gfs_seamless", "Open-Meteo (US model)"),
                _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Not an Open-Meteo source."),
            };
            Source = source;
        }

        /// <summary>
        /// Returns an Actual record: the current conditions (a 15-minute value).
        /// </summary>
        public async Task<WeatherRecord> GetCurrentConditionsAsync(Location location)
        {
            var fetchedAtUtc = DateTime.UtcNow;
            var response = await FetchAsync(location, $"current={Variables}");

            var current = Required(response.Current, "current conditions");

            // A 15-minute value (current.Interval = 900 s); a whole number of hours can't express it: interval 0.
            return Actual(location, fetchedAtUtc, ParseUtc(current.Time), intervalHours: 0, new WeatherRecord
            {
                TemperatureC = current.Temperature2m,
                HumidityPercent = current.RelativeHumidity2m,
                PrecipitationMm = current.Precipitation,
                WindSpeedMs = current.WindSpeed10m,
            });
        }

        /// <summary>
        /// Returns one Forecast record for each hour from now to the end of the forecast range.
        /// </summary>
        public async Task<List<WeatherRecord>> GetForecastAsync(Location location)
        {
            var fetchedAtUtc = DateTime.UtcNow;
            var response = await FetchAsync(location, $"hourly={Variables}&forecast_days={DaysDepth}");

            var hourly = Required(response.Hourly, "hourly forecast");

            var records = new List<WeatherRecord>();
            for (var i = 0; i < hourly.Time.Length; i++)
            {
                var targetTimeUtc = ParseUtc(hourly.Time[i]);

                // The hourly series starts at 00:00 today; hours already past are not forecasts.
                if (IsPast(targetTimeUtc, fetchedAtUtc))
                    continue;

                // Past the model's range the values are null.
                if (hourly.Temperature2m[i] is not { } temperature ||
                    hourly.WindSpeed10m[i] is not { } windSpeed ||
                    hourly.Precipitation[i] is not { } precipitation)
                    continue;

                // Hourly precipitation is the sum over the preceding hour: interval 1.
                records.Add(Forecast(location, fetchedAtUtc, targetTimeUtc, intervalHours: 1, new WeatherRecord
                {
                    TemperatureC = temperature,
                    HumidityPercent = hourly.RelativeHumidity2m[i],
                    PrecipitationMm = precipitation,
                    WindSpeedMs = windSpeed,
                }));
            }

            return records;
        }

        /// <summary>
        /// Calls the API with the settings both methods share, plus <paramref name="query"/>
        /// (which data to return).
        /// </summary>
        private async Task<OpenMeteoResponse> FetchAsync(Location location, string query)
        {
            // timezone=GMT: times come back in UTC, as WeatherRecord stores them.
            // wind_speed_unit=ms: the default is km/h, WeatherRecord wants m/s.
            var url = $"{API_URL}?latitude={Coordinate(location.Latitude)}&longitude={Coordinate(location.Longitude)}" +
                $"&models={_model}&wind_speed_unit=ms&timezone=GMT&{query}";

            return await GetJsonAsync<OpenMeteoResponse>(url);
        }

        private static DateTime ParseUtc(string time) =>
            DateTime.ParseExact(time, TimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    }
}

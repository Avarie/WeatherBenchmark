using System.Globalization;
using WeatherBenchmark.Models;
using WeatherBenchmark.Sources.OpenMeteoCom;

namespace WeatherBenchmark.Tests.Sources;

/// <summary>
/// Calls the real Open-Meteo API, so it needs network access and can fail when the
/// service is down or overloaded. Skip with: dotnet test --filter "Category!=Integration"
/// </summary>
[Trait("Category", "Integration")]
public class OpenMeteoSourceTests
{
    private static readonly Location Kharkiv = new()
    {
        Id = 42,
        Name = "Kharkiv",
        Latitude = 49.9935,
        Longitude = 36.2304,
        TimeZoneId = "Europe/Kyiv",
    };

    public OpenMeteoSourceTests()
    {
        // A culture with a decimal comma: coordinates must still go into the URL as "49.9935".
        CultureInfo.CurrentCulture = new CultureInfo("uk-UA");
    }

    [Theory]
    [InlineData(WeatherSource.OpenMeteoEcmwf)]
    [InlineData(WeatherSource.OpenMeteoGfs)]
    public async Task GetCurrentConditionsAsync_ReturnsActualRecord(WeatherSource source)
    {
        var before = DateTime.UtcNow;
        var actual = await new OpenMeteoSource(source).GetCurrentConditionsAsync(Kharkiv);
        var after = DateTime.UtcNow;

        AssertCommon([actual], source, before, after);

        // The current conditions: lead time 0, at most an hour old.
        Assert.Equal(WeatherRecordType.Actual, actual.RecordType);
        Assert.Equal(0, actual.LeadTimeHours);
        Assert.InRange(actual.TargetTimeUtc, actual.FetchedAtUtc.AddHours(-1), actual.FetchedAtUtc.AddMinutes(15));
    }

    [Theory]
    [InlineData(WeatherSource.OpenMeteoEcmwf)]
    [InlineData(WeatherSource.OpenMeteoGfs)]
    public async Task GetForecastAsync_ReturnsHourlyForecast(WeatherSource source)
    {
        var before = DateTime.UtcNow;
        var forecasts = await new OpenMeteoSource(source).GetForecastAsync(Kharkiv);
        var after = DateTime.UtcNow;

        // Forecasts only: hourly, starting from now, with no gaps, covering at least a week.
        Assert.True(forecasts.Count >= 24 * 7, $"Expected at least a week of hourly forecasts, got {forecasts.Count}.");
        AssertCommon(forecasts, source, before, after);
        Assert.All(forecasts, f => Assert.Equal(WeatherRecordType.Forecast, f.RecordType));

        var fetchedAtUtc = forecasts[0].FetchedAtUtc;

        Assert.True(forecasts[0].TargetTimeUtc >= fetchedAtUtc);
        Assert.True(forecasts[0].TargetTimeUtc <= fetchedAtUtc.AddHours(1));

        for (var i = 0; i < forecasts.Count; i++)
        {
            var f = forecasts[i];
            Assert.Equal(1, f.IntervalHours);
            Assert.Equal(0, f.TargetTimeUtc.Minute);
            Assert.Equal((int)Math.Ceiling((f.TargetTimeUtc - fetchedAtUtc).TotalHours), f.LeadTimeHours);
            if (i > 0)
                Assert.Equal(TimeSpan.FromHours(1), f.TargetTimeUtc - forecasts[i - 1].TargetTimeUtc);
        }
    }

    /// <summary>
    /// Every record: the right location and source, one fetch time, UTC times, plausible values.
    /// </summary>
    private static void AssertCommon(List<WeatherRecord> records, WeatherSource source, DateTime before, DateTime after)
    {
        var fetchedAtUtc = records[0].FetchedAtUtc;
        Assert.InRange(fetchedAtUtc, before, after);
        Assert.All(records, r =>
        {
            Assert.Equal(Kharkiv.Id, r.LocationId);
            Assert.Equal(source, r.Source);
            Assert.Equal(fetchedAtUtc, r.FetchedAtUtc);
            Assert.Equal(DateTimeKind.Utc, r.FetchedAtUtc.Kind);
            Assert.Equal(DateTimeKind.Utc, r.TargetTimeUtc.Kind);
            Assert.InRange(r.TemperatureC, -60, 60);
            Assert.InRange(r.WindSpeedMs, 0, 80); // m/s; km/h would be ~3.6x higher
            Assert.InRange(r.PrecipitationMm, 0, 200);
            Assert.NotNull(r.HumidityPercent);
            Assert.InRange(r.HumidityPercent.Value, 0, 100);
        });
    }
}

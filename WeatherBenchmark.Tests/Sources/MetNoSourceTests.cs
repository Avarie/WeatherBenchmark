using System.Globalization;
using WeatherBenchmark.Models;
using WeatherBenchmark.Sources.MetNo;

namespace WeatherBenchmark.Tests.Sources;

/// <summary>
/// Calls the real MET Norway API, so it needs network access and can fail when the
/// service is down. Skip with: dotnet test --filter "Category!=Integration"
/// </summary>
[Trait("Category", "Integration")]
public class MetNoSourceTests
{
    private static readonly Location Kharkiv = new()
    {
        Id = 42,
        Name = "Kharkiv",
        Latitude = 49.99351234, // more than 4 decimals: the source must round them (MET's terms)
        Longitude = 36.23041234,
        TimeZoneId = "Europe/Kyiv",
    };

    public MetNoSourceTests()
    {
        // A culture with a decimal comma: coordinates must still go into the URL as "49.9935".
        CultureInfo.CurrentCulture = new CultureInfo("uk-UA");
    }

    [Fact]
    public async Task GetCurrentConditionsAsync_ReturnsActualRecordForCurrentHour()
    {
        var before = DateTime.UtcNow;
        var r = await new MetNoSource("WeatherBenchmark-tests/1.0").GetCurrentConditionsAsync(Kharkiv);
        var after = DateTime.UtcNow;

        Assert.Equal(Kharkiv.Id, r.LocationId);
        Assert.Equal(WeatherSource.MetNo, r.Source);
        Assert.Equal(WeatherRecordType.Actual, r.RecordType);
        Assert.Equal(0, r.LeadTimeHours);
        Assert.Equal(1, r.IntervalHours);
        Assert.InRange(r.FetchedAtUtc, before, after);
        Assert.Equal(DateTimeKind.Utc, r.TargetTimeUtc.Kind);

        // The hour in progress: started within the last hour (or the first hour MET has, if just ahead).
        Assert.Equal(0, r.TargetTimeUtc.Minute);
        Assert.InRange(r.TargetTimeUtc, r.FetchedAtUtc.AddHours(-1), r.FetchedAtUtc.AddHours(1));

        Assert.InRange(r.TemperatureC, -60, 60);
        Assert.InRange(r.WindSpeedMs, 0, 80);
        Assert.InRange(r.PrecipitationMm, 0, 200);
        Assert.NotNull(r.HumidityPercent);
        Assert.InRange(r.HumidityPercent.Value, 0, 100);
        Assert.NotNull(r.WindDirectionDeg);
        Assert.InRange(r.WindDirectionDeg.Value, 0, 359);
        Assert.NotNull(r.PressureHpa);
        Assert.InRange(r.PressureHpa.Value, 850, 1100);
        Assert.NotNull(r.CloudCoverPercent);
        Assert.InRange(r.CloudCoverPercent.Value, 0, 100);
        Assert.False(string.IsNullOrEmpty(r.ConditionText));
    }

    [Fact]
    public async Task GetForecastAsync_ReturnsHourlyThenSixHourlySteps()
    {
        var before = DateTime.UtcNow;
        var forecasts = await new MetNoSource("WeatherBenchmark-tests/1.0").GetForecastAsync(Kharkiv);
        var after = DateTime.UtcNow;

        // MET reaches about 9.5 days: hourly for ~2.5 days, then every 6 hours.
        Assert.True(forecasts.Count >= 48 + 4 * 5, $"Expected at least ~7 days of steps, got {forecasts.Count}.");
        var fetchedAtUtc = forecasts[0].FetchedAtUtc;
        Assert.InRange(fetchedAtUtc, before, after);
        Assert.True(forecasts[^1].TargetTimeUtc >= fetchedAtUtc.AddDays(7));

        // Starts within the next hour, hourly first.
        Assert.InRange(forecasts[0].TargetTimeUtc, fetchedAtUtc, fetchedAtUtc.AddHours(1));
        Assert.All(forecasts.Take(24), f => Assert.Equal(1, f.IntervalHours));

        for (var i = 0; i < forecasts.Count; i++)
        {
            var f = forecasts[i];
            Assert.Equal(WeatherSource.MetNo, f.Source);
            Assert.Equal(WeatherRecordType.Forecast, f.RecordType);
            Assert.Equal(Kharkiv.Id, f.LocationId);
            Assert.Equal(fetchedAtUtc, f.FetchedAtUtc);
            Assert.Equal(DateTimeKind.Utc, f.TargetTimeUtc.Kind);
            Assert.Equal(0, f.TargetTimeUtc.Minute);
            Assert.Equal((int)Math.Ceiling((f.TargetTimeUtc - fetchedAtUtc).TotalHours), f.LeadTimeHours);
            Assert.Contains(f.IntervalHours, new[] { 1, 6 });

            // Precipitation covers the period ending at the target time: the gap since the previous step.
            if (i > 0)
                Assert.Equal(TimeSpan.FromHours(f.IntervalHours), f.TargetTimeUtc - forecasts[i - 1].TargetTimeUtc);

            Assert.InRange(f.TemperatureC, -60, 60);
            Assert.InRange(f.WindSpeedMs, 0, 80);
            Assert.InRange(f.PrecipitationMm, 0, 300);
            Assert.NotNull(f.HumidityPercent);
            Assert.InRange(f.HumidityPercent.Value, 0, 100);
        }

        Assert.Contains(forecasts, f => f.IntervalHours == 6);
    }
}

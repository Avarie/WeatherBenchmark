using WeatherBenchmark.Models;
using WeatherBenchmark.Services;

namespace WeatherBenchmark.Tests.Services;

public class PastForecastQueryTests
{
    private static readonly DateTime Now = Utc(23, 20);

    [Fact]
    public void Build_TakesTheSameDayOfEveryBulk_ByLocalDate()
    {
        // Every bulk: hourly from 10:00 UTC on its date, 4 days long. Kyiv is UTC+2 in December.
        var forecasts = new[] { 20, 21, 22 }.SelectMany(bulkDay =>
            Enumerable.Range(0, 96)
                .Select(hour => new PastRecord(WeatherSource.MetNo, Utc(bulkDay), Utc(bulkDay, 10).AddHours(hour), bulkDay, 3, 80, 1)))
            .Where(r => r.TargetTimeUtc <= Now)
            .ToList();

        var data = PastForecastQuery.Build("Europe/Kyiv", forecasts, [], Now, s => s.ToString());

        Assert.Equal([1, 2, 3, 4], data.Days.Select(d => d.Day));

        // Day 1 ends at local midnight (22:00 UTC): 12 hours of each bulk.
        Assert.Equal(36, Points(data, 1).Count);
        Assert.Equal(Ms(Utc(20, 21)), Points(data, 1)[11].T);

        // Day 2: the whole next date of each bulk, joined; the last one only up to now.
        var day2 = Points(data, 2);
        Assert.Equal(Ms(Utc(20, 22)), day2[0].T);
        Assert.Equal(Ms(Now), day2[^1].T);
        Assert.Equal(day2.Count, day2.Select(p => p.T).Distinct().Count());
        Assert.All(day2.Take(24), p => Assert.Equal(20, p.C));
        Assert.All(day2.Skip(24).Take(24), p => Assert.Equal(21, p.C));
    }

    [Fact]
    public void Build_PutsActualsOnTheNearestHour_AndKeepsTheClosest()
    {
        var forecasts = new[] { new PastRecord(WeatherSource.MetNo, Utc(23), Utc(23, 10), 1, 3, 80, 1) };
        var actuals = new[]
        {
            Actual(Utc(23, 9), 5),                  // before the first forecast: left out
            Actual(Utc(23, 11).AddMinutes(-15), 6), // 10:45 → 11:00, but there is a reading at 11:00
            Actual(Utc(23, 11), 7),
            Actual(Utc(23, 12).AddMinutes(15), 8),  // 12:15 → 12:00
        };

        var data = PastForecastQuery.Build("Europe/Kyiv", forecasts, actuals, Now, s => s.ToString());

        Assert.Equal([(Ms(Utc(23, 11)), 7d), (Ms(Utc(23, 12)), 8d)], Assert.Single(data.Actual).Points.Select(p => (p.T, p.C)));
    }

    private static List<PastPoint> Points(PastForecastData data, int day) =>
        Assert.Single(data.Days.Single(d => d.Day == day).Series).Points;

    private static PastRecord Actual(DateTime time, double temperature) => new(WeatherSource.OpenMeteoGfs, null, time, temperature, 3, 80, 0);
    private static DateTime Utc(int day, int hour = 0) => new(2026, 12, day, hour, 0, 0, DateTimeKind.Utc);
    private static long Ms(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds();
}

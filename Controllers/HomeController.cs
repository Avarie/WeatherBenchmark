using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;
using WeatherBenchmark.Helpers;
using WeatherBenchmark.Models;
using WeatherBenchmark.Services;

namespace WeatherBenchmark.Controllers;

public class HomeController(WeatherBenchmarkDbContext db, SourceCatalog sources, FrontPageSettings frontPage, PastForecastQuery pastForecasts) : Controller
{
    public async Task<IActionResult> Index(int? locationId, CancellationToken cancellationToken)
    {
        var locations = await db.Locations.AsNoTracking()
            .Where(l => l.IsActive)
            .OrderBy(l => l.Name)
            .ToListAsync(cancellationToken);

        var location = locations.FirstOrDefault(l => l.Id == locationId) ?? locations.FirstOrDefault();
        if (location is null)
            return View(new HomeViewModel { Locations = locations });

        var timeZone = TimeZoneInfo.TryFindSystemTimeZoneById(location.TimeZoneId, out var tz) ? tz : TimeZoneInfo.Utc;

        // The latest current-conditions reading from each source.
        var latestActuals = await db.WeatherRecords.AsNoTracking()
            .Where(r => r.LocationId == location.Id && r.RecordType == WeatherRecordType.Actual)
            .GroupBy(r => r.Source)
            .Select(g => g.OrderByDescending(r => r.TargetTimeUtc).ThenByDescending(r => r.Id).First())
            .ToListAsync(cancellationToken);

        // Only the sources chosen in Admin → Front page (null: all of them).
        var shown = await frontPage.GetShownCurrentSourcesAsync(cancellationToken);

        var current = latestActuals
            .Where(r => shown is null || shown.Contains(r.Source))
            .OrderBy(r => r.Source)
            .Select(r => new CurrentReading(sources.GetTitle(r.Source), SourceCatalog.GetColorSlot(r.Source), r))
            .ToList();

        return View(new HomeViewModel
        {
            Locations = locations,
            Location = location,
            TimeZone = timeZone,
            Current = current,
            Forecast = new ForecastChartData
            {
                TimeZone = location.TimeZoneId,
                Series = await GetLatestForecastsAsync(location.Id, cancellationToken),
            },
        });
    }

    /// <summary>
    /// Data for the past-forecast charts (PastForecastData, JSON). Loaded by the front page after it is shown,
    /// because a month of it is large. <paramref name="months"/>: how far back; 0 for everything stored.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> PastForecasts(
        int locationId, [Range(0, 120)] int months = 1, CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
            return BadRequest();

        var location = await db.Locations.AsNoTracking()
            .SingleOrDefaultAsync(l => l.Id == locationId && l.IsActive, cancellationToken);

        return location is null ? NotFound() : Json(await pastForecasts.GetAsync(location, months == 0 ? null : months, cancellationToken));
    }

    /// <summary>For each source, every hour of the most recent forecast it delivered.</summary>
    private async Task<List<ForecastSeries>> GetLatestForecastsAsync(int locationId, CancellationToken cancellationToken)
    {
        var forecasts = db.WeatherRecords.AsNoTracking()
            .Where(r => r.LocationId == locationId && r.RecordType == WeatherRecordType.Forecast);

        var latestRuns = await forecasts
            .GroupBy(r => r.Source)
            .Select(g => new { Source = g.Key, FetchedAtUtc = g.Max(r => r.FetchedAtUtc) })
            .ToListAsync(cancellationToken);

        var series = new List<ForecastSeries>();
        foreach (var run in latestRuns.OrderBy(r => r.Source))
        {
            var records = await forecasts
                .Where(r => r.Source == run.Source && r.FetchedAtUtc == run.FetchedAtUtc)
                .OrderBy(r => r.TargetTimeUtc)
                .ToListAsync(cancellationToken);

            series.Add(new ForecastSeries
            {
                Title = sources.GetTitle(run.Source),
                ColorSlot = SourceCatalog.GetColorSlot(run.Source),
                FetchedAt = new DateTimeOffset(run.FetchedAtUtc).ToUnixTimeMilliseconds(),
                Points = records
                    .Select(r => new ForecastPoint(
                        new DateTimeOffset(r.TargetTimeUtc).ToUnixTimeMilliseconds(),
                        r.TemperatureC, r.HumidityPercent, r.WindSpeedMs, r.PrecipitationMm, r.IntervalHours))
                    .ToList(),
            });
        }

        return series;
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}

using Hangfire;
using Hangfire.Common;
using Hangfire.Dashboard;
using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;

namespace WeatherBenchmark.Jobs;

/// <summary>
/// Job title in the Hangfire dashboard for jobs whose first argument is a location ID: {0} is the
/// location's name instead of the ID ("Forecast: Kharkiv, MetNo"). The name is looked up when the title
/// is shown, so the job keeps only the ID, and jobs already queued or finished get the name as well.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class LocationJobDisplayNameAttribute(string displayName) : JobDisplayNameAttribute(displayName)
{
    private static readonly object NamesKey = new();

    public override string Format(DashboardContext context, Job job)
    {
        var args = job.Args.ToArray();
        if (args is [int locationId, ..])
            args[0] = GetNames(context).GetValueOrDefault(locationId) ?? $"location {locationId}"; // e.g. deleted since

        return string.Format(DisplayName, args);
    }

    /// <summary>All location names, read once per dashboard request: a page lists many jobs.</summary>
    private static Dictionary<int, string> GetNames(DashboardContext context)
    {
        var http = context.GetHttpContext();
        if (http.Items[NamesKey] is not Dictionary<int, string> names)
        {
            names = http.RequestServices.GetRequiredService<WeatherBenchmarkDbContext>()
                .Locations.AsNoTracking().ToDictionary(l => l.Id, l => l.Name);
            http.Items[NamesKey] = names;
        }
        return names;
    }
}

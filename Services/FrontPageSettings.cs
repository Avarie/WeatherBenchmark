using WeatherBenchmark.Models;

namespace WeatherBenchmark.Services;

/// <summary>
/// Which current-weather sources the front page shows (set in Admin → Front page; stored in the
/// Settings table under "FrontPage:CurrentSources"). Not set means all sources, also ones added later.
/// Only display is affected: every source is still collected.
/// </summary>
public class FrontPageSettings(SettingsStore settings)
{
    /// <summary>The sources to show, or null to show all of them.</summary>
    public async Task<HashSet<WeatherSource>?> GetShownCurrentSourcesAsync(CancellationToken cancellationToken = default)
    {
        var setting = await settings.GetAsync<FrontPageSourcesSetting>(SettingKeys.FrontPageCurrentSources, cancellationToken);
        return setting is null || setting.ShowAllCurrentSources ? null : setting.CurrentSources.ToHashSet();
    }

    /// <summary>Shows only <paramref name="sources"/>, or all sources when null.</summary>
    public async Task SetShownCurrentSourcesAsync(IReadOnlyCollection<WeatherSource>? sources, CancellationToken cancellationToken = default)
    {
        if (sources is { Count: 0 })
            throw new ArgumentException("Choose at least one source, or null for all.", nameof(sources));

        var setting = sources is null
            ? new FrontPageSourcesSetting(ShowAllCurrentSources: true, CurrentSources: [])
            : new FrontPageSourcesSetting(ShowAllCurrentSources: false, CurrentSources: sources.Distinct().Order().ToList());
        await settings.SetAsync(SettingKeys.FrontPageCurrentSources, setting, cancellationToken);
    }
}

using WeatherBenchmark.Models;
using WeatherBenchmark.Sources;

namespace WeatherBenchmark.Helpers;

/// <summary>
/// Names and chart colours for every <see cref="WeatherSource"/>, taken from the registered
/// sources. Stored records keep only the enum value, so this is how pages label them.
/// </summary>
public class SourceCatalog
{
    private readonly Dictionary<WeatherSource, string> _titles;

    public SourceCatalog(IEnumerable<IWeatherSource> sources)
    {
        _titles = sources.ToDictionary(s => s.Source, s => s.Title);
    }

    /// <summary>The source's Title, or the enum name for a source that is no longer registered.</summary>
    public string GetTitle(WeatherSource source) =>
        _titles.TryGetValue(source, out var title) ? title : source.ToString();

    /// <summary>True when a source class for this value is registered (it collects data).</summary>
    public bool IsRegistered(WeatherSource source) => _titles.ContainsKey(source);

    /// <summary>
    /// 1-based colour slot for charts, fixed per source (its position in the enum), so a source
    /// keeps its colour no matter which other sources have data.
    /// </summary>
    public static int GetColorSlot(WeatherSource source) =>
        Array.IndexOf(Enum.GetValues<WeatherSource>(), source) + 1;
}

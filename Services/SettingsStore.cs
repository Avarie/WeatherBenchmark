using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;
using WeatherBenchmark.Models;

namespace WeatherBenchmark.Services;

/// <summary>
/// Reads and writes the small settings in the Settings table (key → JSON value).
/// Keys and value types: <see cref="SettingKeys"/>. Enums are stored by name, e.g. "MetNo".
/// </summary>
public class SettingsStore(WeatherBenchmarkDbContext db)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The setting's value, or default when it is not set.</summary>
    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        var json = await db.Settings.AsNoTracking()
            .Where(s => s.Key == key)
            .Select(s => s.JsonValue)
            .SingleOrDefaultAsync(cancellationToken);
        return json is null ? default : JsonSerializer.Deserialize<T>(json, JsonOptions);
    }

    /// <summary>Creates or replaces the setting.</summary>
    public async Task SetAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(value, JsonOptions);
        var setting = await db.Settings.FindAsync([key], cancellationToken);
        if (setting is null)
            db.Settings.Add(new Setting { Key = key, JsonValue = json });
        else
            setting.JsonValue = json;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Deletes the setting, so its default applies again.</summary>
    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        await db.Settings.Where(s => s.Key == key).ExecuteDeleteAsync(cancellationToken);
    }
}

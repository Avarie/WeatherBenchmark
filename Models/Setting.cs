using System.ComponentModel.DataAnnotations;

namespace WeatherBenchmark.Models;

/// <summary>
/// One small application setting: a key and its value as JSON. Read and written through
/// Services/SettingsStore; the keys and value types are listed in <see cref="SettingKeys"/>.
/// </summary>
public class Setting
{
    [Key, MaxLength(100)]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string JsonValue { get; set; } = "null";
}

/// <summary>The settings kept in the Settings table, and the type each value is stored as.</summary>
public static class SettingKeys
{
    /// <summary><see cref="AdminPasswordSetting"/>: the password set on Admin → Change password.</summary>
    public const string AdminPassword = "Admin:Password";

    /// <summary><see cref="FrontPageSourcesSetting"/>: which current-weather sources the front page shows.</summary>
    public const string FrontPageCurrentSources = "FrontPage:CurrentSources";

    /// <summary><see cref="ApiKeysSetting"/>: API keys of weather sources, set on the Admin page.</summary>
    public const string ApiKeys = "ApiKeys";

    /// <summary><see cref="ApiCallsSetting"/>: API calls the jobs sent today to a source with a daily limit.</summary>
    public static string ApiCalls(WeatherSource source) => $"ApiCalls:{source}";
}

/// <summary>
/// The admin password as a hash (never the password itself). IsDefault: still the built-in
/// default password, created automatically; the Admin page asks to change it.
/// </summary>
public record AdminPasswordSetting(string PasswordHash, DateTime UpdatedAtUtc, bool IsDefault = false);

/// <summary>All current-weather sources, or only <see cref="CurrentSources"/>. Not set means all.</summary>
public record FrontPageSourcesSetting(bool ShowAllCurrentSources, List<WeatherSource> CurrentSources);

/// <summary>API keys by source, e.g. { "OpenWeatherMap": { "apiKey": "...", "updatedAtUtc": "..." } }.</summary>
public class ApiKeysSetting : Dictionary<WeatherSource, ApiKeyEntry>;

public record ApiKeyEntry(string ApiKey, DateTime UpdatedAtUtc);

/// <summary>How many calls were sent to a source on <see cref="DayUtc"/>; a new day starts again at 0. See Services/ApiCallCounter.</summary>
public record ApiCallsSetting(DateOnly DayUtc, int Count);

using WeatherBenchmark.Models;
using WeatherBenchmark.Services;

namespace WeatherBenchmark.Sources;

/// <summary>
/// Gives a weather source the API key the admin set for it (Admin page → API keys; stored in the
/// Settings table under "ApiKeys"). Sources are singletons, so each call reads the key in its own
/// short-lived scope: a key changed by the admin is used from the next call on.
/// </summary>
public interface IApiKeyProvider
{
    /// <summary>The key for <paramref name="source"/>, or null when none is set.</summary>
    Task<string?> GetApiKeyAsync(WeatherSource source, CancellationToken cancellationToken = default);
}

public class ApiKeyProvider(IServiceScopeFactory scopeFactory) : IApiKeyProvider
{
    public async Task<string?> GetApiKeyAsync(WeatherSource source, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<SettingsStore>();
        var keys = await settings.GetAsync<ApiKeysSetting>(SettingKeys.ApiKeys, cancellationToken);
        return keys is not null && keys.TryGetValue(source, out var entry) ? entry.ApiKey : null;
    }
}

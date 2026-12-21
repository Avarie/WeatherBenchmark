using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;
using WeatherBenchmark.Helpers;
using WeatherBenchmark.Models;
using WeatherBenchmark.Services;
using WeatherBenchmark.Sources;

namespace WeatherBenchmark.Controllers;

[Authorize(Roles = AccountController.AdminRole)]
public class AdminController(
    WeatherBenchmarkDbContext db,
    SourceCatalog sources,
    AdminCredentialStore credentials,
    FrontPageSettings frontPage,
    SettingsStore settings,
    ApiCallCounter callCounter,
    IEnumerable<IWeatherSource> weatherSources,
    GeocodingClient geocoding,
    ILogger<AdminController> logger) : Controller
{
    /// <summary>The sources that provide current conditions (the front-page choice is among these).</summary>
    private IEnumerable<IWeatherCurrentSource> CurrentSources => weatherSources.OfType<IWeatherCurrentSource>();

    /// <summary>The sources whose API needs a key: only these are listed under API keys.</summary>
    private IEnumerable<IWeatherSource> KeySources => weatherSources.Where(s => s.RequiresApiKey);

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var shown = await frontPage.GetShownCurrentSourcesAsync(cancellationToken);

        var locations = await db.Locations.AsNoTracking().OrderBy(l => l.Name).ToListAsync(cancellationToken);
        var keys = await settings.GetAsync<ApiKeysSetting>(SettingKeys.ApiKeys, cancellationToken) ?? [];

        var apiKeys = new List<ApiKeyRow>();
        foreach (var source in KeySources.OrderBy(s => s.Source))
        {
            var key = keys.GetValueOrDefault(source.Source);
            apiKeys.Add(new ApiKeyRow(source.Source, source.Title, IsSet: key is not null, key?.UpdatedAtUtc,
                source.MaxCallsPerDay, await callCounter.GetTodayCountAsync(source.Source, cancellationToken)));
        }

        return View(new AdminIndexViewModel
        {
            Locations = locations,
            ApiKeys = apiKeys,
            UsesDefaultPassword = await credentials.UsesDefaultPasswordAsync(cancellationToken),
            ShowAllCurrentSources = shown is null,
            CurrentSources = CurrentSources
                .OrderBy(s => s.Source)
                .Select(s => new CurrentSourceOption(s.Source, s.Title, shown?.Contains(s.Source) ?? true))
                .ToList(),
        });
    }

    // ---------- Front page ----------

    /// <param name="mode">"all": every current-weather source; "selected": only <paramref name="selected"/>.</param>
    [HttpPost]
    public async Task<IActionResult> SaveFrontPageSources(string mode, List<WeatherSource> selected, CancellationToken cancellationToken)
    {
        if (mode == "all")
        {
            await frontPage.SetShownCurrentSourcesAsync(null, cancellationToken);
            TempData["Message"] = "The front page shows all current-weather sources.";
            return RedirectToAction(nameof(Index));
        }

        var registered = CurrentSources.Select(s => s.Source).ToHashSet();
        var chosen = selected.Where(registered.Contains).Distinct().ToList();
        if (mode != "selected" || chosen.Count == 0)
        {
            TempData["Error"] = "Choose at least one current-weather source, or show all.";
            return RedirectToAction(nameof(Index));
        }

        await frontPage.SetShownCurrentSourcesAsync(chosen, cancellationToken);
        TempData["Message"] = $"The front page shows: {string.Join(", ", chosen.OrderBy(s => s).Select(sources.GetTitle))}.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- Password ----------

    [HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordInput());

    // Rate-limited like sign-in: the current password is checked here too.
    [HttpPost]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> ChangePassword(ChangePasswordInput input, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(input);

        if (!await credentials.VerifyAsync(credentials.UserName, input.CurrentPassword, cancellationToken))
        {
            ModelState.AddModelError(nameof(input.CurrentPassword), "The current password is wrong.");
            return View(input);
        }
        if (input.NewPassword == input.CurrentPassword)
        {
            ModelState.AddModelError(nameof(input.NewPassword), "Choose a password different from the current one.");
            return View(input);
        }

        await credentials.SetPasswordAsync(input.NewPassword, cancellationToken);

        // Re-issue this browser's cookie with the new password stamp; other sessions are signed out.
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            await credentials.CreatePrincipalAsync(cancellationToken));

        TempData["Message"] = "Password changed. Other signed-in sessions have been signed out.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- Locations ----------

    [HttpGet]
    public IActionResult CreateLocation() => View("EditLocation", new LocationInput());

    [HttpGet]
    public async Task<IActionResult> EditLocation(int id, CancellationToken cancellationToken)
    {
        var location = await db.Locations.FindAsync([id], cancellationToken);
        if (location is null)
            return NotFound();

        return View(new LocationInput
        {
            Id = location.Id,
            Name = location.Name,
            CountryCode = location.CountryCode,
            CountryName = location.CountryName,
            Latitude = location.Latitude,
            Longitude = location.Longitude,
            TimeZoneId = location.TimeZoneId,
            IsActive = location.IsActive,
        });
    }

    /// <summary>
    /// Places matching <paramref name="name"/>, for the "Find a city" search on the location form (Scripts/location-search.ts).
    /// It only suggests values: the form is still checked by <see cref="SaveLocation"/> when saved.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> FindPlace(string? name, CancellationToken cancellationToken)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length < GeocodingClient.MinNameLength || name.Length > GeocodingClient.MaxNameLength)
            return BadRequest(new { error = $"Enter {GeocodingClient.MinNameLength} to {GeocodingClient.MaxNameLength} characters." });

        try
        {
            return Json(await geocoding.SearchAsync(name, cancellationToken: cancellationToken));
        }
        // Not when the browser went away (the request was cancelled): only when the API failed or timed out.
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
                                   && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "City search for {Name} failed.", name);
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "The city search is not available right now. Enter the values by hand." });
        }
    }

    [HttpPost]
    public async Task<IActionResult> SaveLocation(LocationInput input, CancellationToken cancellationToken)
    {
        // Coordinates use a dot. A comma would be read as a thousands separator ("1,5" as 15),
        // so it's rejected with a clear message instead of saving a wrong value.
        foreach (var field in new[] { nameof(input.Latitude), nameof(input.Longitude) })
        {
            if (Request.Form[field].ToString().Contains(','))
            {
                // Replace any other message for this field, but keep what was typed, so the form shows it again.
                ModelState[field]?.Errors.Clear();
                ModelState.AddModelError(field, $"Use a dot as the decimal separator in {field}, e.g. 49.9935.");
            }
        }

        // An empty time zone is reported by [Required]; only look up one that was entered.
        if (!string.IsNullOrWhiteSpace(input.TimeZoneId) && !TimeZoneInfo.TryFindSystemTimeZoneById(input.TimeZoneId.Trim(), out _))
            ModelState.AddModelError(nameof(input.TimeZoneId), "Unknown time zone. Use an IANA name such as Europe/Kyiv.");

        if (!ModelState.IsValid)
            return View("EditLocation", input);

        Location? location;
        if (input.Id == 0)
        {
            location = new Location();
            db.Locations.Add(location);
        }
        else
        {
            location = await db.Locations.FindAsync([input.Id], cancellationToken);
            if (location is null)
                return NotFound();
        }

        // Same place as before (an edit that keeps name and country): its IDs at sources still apply if a lookup fails.
        var samePlace = location.Name == input.Name.Trim() && location.CountryCode == (input.CountryCode?.Trim().ToUpperInvariant() ?? string.Empty);

        location.Name = input.Name.Trim();
        location.CountryCode = input.CountryCode?.Trim().ToUpperInvariant() ?? string.Empty;
        location.CountryName = input.CountryName?.Trim() ?? string.Empty;
        location.Latitude = input.Latitude;
        location.Longitude = input.Longitude;
        location.TimeZoneId = input.TimeZoneId.Trim();
        location.IsActive = input.IsActive;

        var notes = await FindSourceLocationIdsAsync(location, samePlace, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        TempData["Message"] = string.Join(" ", [$"Location \"{location.Name}\" saved.", .. notes]);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>The sources whose API finds places by their own ID (IWeatherSource.UsesLocationIds).</summary>
    private IEnumerable<IWeatherSource> LocationIdSources => weatherSources.Where(s => s.UsesLocationIds).OrderBy(s => s.Source);

    /// <summary>
    /// Fills in the location's ID at each source that uses IDs, looked up on every save
    /// (IWeatherSource.FindLocationIdAsync), so it follows a changed name or country. Only for sources
    /// that cover the location's country; at the others the location has no ID (the source skips it).
    /// When a lookup fails (site down), the ID found before is kept if <paramref name="samePlace"/>.
    /// Returns what the admin should know, e.g. "GeoData UA ID: 24550." A failed lookup doesn't stop the save.
    /// </summary>
    private async Task<List<string>> FindSourceLocationIdsAsync(Location location, bool samePlace, CancellationToken cancellationToken)
    {
        var notes = new List<string>();
        var ids = new Dictionary<string, string>();

        foreach (var source in LocationIdSources)
        {
            if (!source.CoversCountry(location))
                continue;

            var key = source.Source.ToString();
            try
            {
                if (await source.FindLocationIdAsync(location, cancellationToken) is { Length: > 0 } found)
                {
                    ids[key] = found;
                    notes.Add($"{source.Title} ID: {found}.");
                }
                else
                {
                    notes.Add($"No {source.Title} ID found for \"{location.Name}\", so {source.Title} skips this location.");
                }
            }
            catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Looking up the {Source} ID of {Location} failed.", source.Source, location.Name);
                if (samePlace && location.GetSourceLocationId(source.Source) is { } previous)
                {
                    ids[key] = previous;
                    notes.Add($"The {source.Title} ID lookup failed ({ex.Message}); the ID found before ({previous}) is kept.");
                }
                else
                {
                    notes.Add($"The {source.Title} ID lookup failed ({ex.Message}): save the location again later to retry.");
                }
            }
        }

        // Kept: IDs of sources no longer registered.
        foreach (var (key, id) in location.SourceLocationIds.Where(i => !LocationIdSources.Any(s => s.Source.ToString() == i.Key)))
            ids[key] = id;

        location.SourceLocationIds = ids;
        return notes;
    }

    /// <summary>
    /// Deletes a location. The database deletes its weather records with it (cascade on WeatherRecords.LocationId).
    /// To stop collecting but keep the history, make the location inactive instead.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> DeleteLocation(int id, CancellationToken cancellationToken)
    {
        var location = await db.Locations.FindAsync([id], cancellationToken);
        if (location is null)
        {
            TempData["Error"] = "That location no longer exists.";
            return RedirectToAction(nameof(Index));
        }

        db.Locations.Remove(location);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Location {LocationId} ({Name}) deleted with its weather records.", location.Id, location.Name);
        TempData["Message"] = $"Location \"{location.Name}\" deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- API keys ----------

    [HttpPost]
    public async Task<IActionResult> SaveApiKey(WeatherSource source, string? apiKey, CancellationToken cancellationToken)
    {
        // Only the sources listed on the page: registered, and their API needs a key.
        if (!KeySources.Any(s => s.Source == source))
            return BadRequest();

        apiKey = apiKey?.Trim();
        if (string.IsNullOrEmpty(apiKey) || apiKey.Length > 500)
        {
            TempData["Error"] = "Enter a key of up to 500 characters.";
            return RedirectToAction(nameof(Index));
        }

        var keys = await settings.GetAsync<ApiKeysSetting>(SettingKeys.ApiKeys, cancellationToken) ?? [];
        keys[source] = new ApiKeyEntry(apiKey, DateTime.UtcNow);
        await settings.SetAsync(SettingKeys.ApiKeys, keys, cancellationToken);

        TempData["Message"] = $"API key for {sources.GetTitle(source)} saved.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// The "Check" button: one simple request to the source's API with the saved key (IWeatherSource.CheckApiKeyAsync).
    /// Only when the admin asks; it is not counted against the source's daily limit of forecast calls.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CheckApiKey(WeatherSource source, CancellationToken cancellationToken)
    {
        if (KeySources.FirstOrDefault(s => s.Source == source) is not { } keySource)
            return BadRequest();

        var keys = await settings.GetAsync<ApiKeysSetting>(SettingKeys.ApiKeys, cancellationToken);
        if (keys?.GetValueOrDefault(source) is not { } key)
        {
            TempData["Error"] = $"No API key is set for {keySource.Title}.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await keySource.CheckApiKeyAsync(key.ApiKey, timeout.Token);
            TempData["Message"] = $"The {keySource.Title} API accepted the key.";
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "API key check for {Source} failed.", source);
            TempData["Error"] = ex.StatusCode switch
            {
                System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                    => $"The {keySource.Title} API refused the key. {ex.Message}",
                null => $"The {keySource.Title} API could not be reached: {ex.Message}",
                _ => $"The {keySource.Title} API answered with an error, so the key is not confirmed. {ex.Message}",
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TempData["Error"] = $"The {keySource.Title} API did not answer within 15 seconds.";
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> RemoveApiKey(WeatherSource source, CancellationToken cancellationToken)
    {
        var keys = await settings.GetAsync<ApiKeysSetting>(SettingKeys.ApiKeys, cancellationToken);
        if (keys is not null && keys.Remove(source))
        {
            if (keys.Count == 0)
                await settings.RemoveAsync(SettingKeys.ApiKeys, cancellationToken);
            else
                await settings.SetAsync(SettingKeys.ApiKeys, keys, cancellationToken);
        }

        TempData["Message"] = $"API key for {sources.GetTitle(source)} removed.";
        return RedirectToAction(nameof(Index));
    }
}

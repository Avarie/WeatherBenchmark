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
    IEnumerable<IWeatherSource> weatherSources,
    GeocodingClient geocoding,
    ILogger<AdminController> logger) : Controller
{
    /// <summary>The sources that provide current conditions (the front-page choice is among these).</summary>
    private IEnumerable<IWeatherCurrentSource> CurrentSources => weatherSources.OfType<IWeatherCurrentSource>();

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var shown = await frontPage.GetShownCurrentSourcesAsync(cancellationToken);

        var locations = await db.Locations.AsNoTracking().OrderBy(l => l.Name).ToListAsync(cancellationToken);
        var keys = await settings.GetAsync<ApiKeysSetting>(SettingKeys.ApiKeys, cancellationToken) ?? [];

        var apiKeys = Enum.GetValues<WeatherSource>()
            .Select(source => keys.TryGetValue(source, out var key)
                ? new ApiKeyRow(source, sources.GetTitle(source), sources.IsRegistered(source), IsSet: true, key.UpdatedAtUtc)
                : new ApiKeyRow(source, sources.GetTitle(source), sources.IsRegistered(source), IsSet: false, null))
            .ToList();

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

        location.Name = input.Name.Trim();
        location.Latitude = input.Latitude;
        location.Longitude = input.Longitude;
        location.TimeZoneId = input.TimeZoneId.Trim();
        location.IsActive = input.IsActive;
        await db.SaveChangesAsync(cancellationToken);

        TempData["Message"] = $"Location \"{location.Name}\" saved.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- API keys ----------

    [HttpPost]
    public async Task<IActionResult> SaveApiKey(WeatherSource source, string? apiKey, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(source))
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

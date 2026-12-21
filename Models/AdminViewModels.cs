using System.ComponentModel.DataAnnotations;

namespace WeatherBenchmark.Models;

public class LoginInput
{
    [Required, Display(Name = "User name")]
    public string UserName { get; set; } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;
}

public class ChangePasswordInput
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Display(Name = "New password")]
    [StringLength(200, MinimumLength = Services.AdminCredentialStore.MinPasswordLength,
        ErrorMessage = "The new password must be at least {2} characters.")]
    public string NewPassword { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Display(Name = "Repeat new password")]
    [Compare(nameof(NewPassword), ErrorMessage = "The two new passwords don't match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class LocationInput
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>ISO 3166-1 alpha-2 code, e.g. UA; optional. Saved in capitals (AdminController.SaveLocation).</summary>
    [RegularExpression(@"^\s*[A-Za-z]{2}\s*$", ErrorMessage = "Enter the two-letter country code, e.g. UA.")]
    [Display(Name = "Country code")]
    public string? CountryCode { get; set; }

    /// <summary>Full English name, e.g. Ukraine; optional.</summary>
    [MaxLength(100), Display(Name = "Country name")]
    public string? CountryName { get; set; }

    [Range(-90, 90)]
    public double Latitude { get; set; }

    [Range(-180, 180)]
    public double Longitude { get; set; }

    [Required, MaxLength(64), Display(Name = "Time zone (IANA)")]
    public string TimeZoneId { get; set; } = "Europe/Kyiv";

    [Display(Name = "Active (collect weather and show on the front page)")]
    public bool IsActive { get; set; } = true;
}

public class AdminIndexViewModel
{
    public List<Location> Locations { get; init; } = [];
    public List<ApiKeyRow> ApiKeys { get; init; } = [];
    /// <summary>True while the admin password is still the built-in default.</summary>
    public bool UsesDefaultPassword { get; init; }

    /// <summary>Front page: show every current-weather source (true) or only the checked ones.</summary>
    public bool ShowAllCurrentSources { get; init; } = true;
    public List<CurrentSourceOption> CurrentSources { get; init; } = [];
}

/// <summary>A registered current-weather source, and whether it is checked for the front page.</summary>
public record CurrentSourceOption(WeatherSource Source, string Title, bool IsChecked);

/// <summary>
/// One row of the API keys table: a registered source that needs a key. The key itself is never sent back to the page.
/// MaxCallsPerDay 0: no daily limit; CallsToday: calls the jobs sent today (UTC).
/// </summary>
public record ApiKeyRow(WeatherSource Source, string Title, bool IsSet, DateTime? UpdatedAtUtc, int MaxCallsPerDay, int CallsToday);

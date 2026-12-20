using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WeatherBenchmark.Models;

namespace WeatherBenchmark.Services;

/// <summary>
/// Checks and changes the admin password. It lives only in the database: a hash in the
/// Settings table under "Admin:Password" (never the password itself).
/// When that setting is missing (a new database, or deleted because the password was forgotten),
/// it is created with the built-in <see cref="AdminOptions.DefaultPassword"/>, to be changed on
/// the Admin → Change password page.
/// </summary>
public class AdminCredentialStore(SettingsStore settings, IOptionsMonitor<AdminOptions> options)
{
    public const string AdminRole = "Admin";

    /// <summary>Claim in the sign-in cookie that changes with the password (see <see cref="ValidatePrincipalAsync"/>).</summary>
    public const string StampClaim = "pwd_stamp";

    public const int MinPasswordLength = 10;

    private static readonly PasswordHasher<string> Hasher = new();

    public string UserName => options.CurrentValue.UserName;

    /// <summary>
    /// The stored password, creating it with the default password when it doesn't exist yet.
    /// Program.cs calls this at startup, so a new database gets it straight away.
    /// </summary>
    public async Task<AdminPasswordSetting> GetPasswordAsync(CancellationToken cancellationToken = default)
    {
        var stored = await settings.GetAsync<AdminPasswordSetting>(SettingKeys.AdminPassword, cancellationToken);
        if (!string.IsNullOrEmpty(stored?.PasswordHash))
            return stored;

        var initial = new AdminPasswordSetting(
            Hasher.HashPassword(UserName, AdminOptions.DefaultPassword), DateTime.UtcNow, IsDefault: true);
        try
        {
            await settings.SetAsync(SettingKeys.AdminPassword, initial, cancellationToken);
            return initial;
        }
        catch (DbUpdateException)
        {
            // Another request created it at the same moment: use that one.
            return await settings.GetAsync<AdminPasswordSetting>(SettingKeys.AdminPassword, cancellationToken)
                ?? throw new InvalidOperationException("The admin password could not be stored.");
        }
    }

    /// <summary>True while the password is still the built-in default.</summary>
    public async Task<bool> UsesDefaultPasswordAsync(CancellationToken cancellationToken = default) =>
        (await GetPasswordAsync(cancellationToken)).IsDefault;

    public async Task<bool> VerifyAsync(string userName, string password, CancellationToken cancellationToken = default)
    {
        var stored = await GetPasswordAsync(cancellationToken);
        var userNameMatches = string.Equals(userName, UserName, StringComparison.OrdinalIgnoreCase);
        var passwordMatches = Hasher.VerifyHashedPassword(UserName, stored.PasswordHash, password) != PasswordVerificationResult.Failed;
        return userNameMatches && passwordMatches;
    }

    /// <summary>Stores the new password (as a hash). It applies from the next request on.</summary>
    public async Task SetPasswordAsync(string newPassword, CancellationToken cancellationToken = default)
    {
        await settings.SetAsync(SettingKeys.AdminPassword,
            new AdminPasswordSetting(Hasher.HashPassword(UserName, newPassword), DateTime.UtcNow, IsDefault: false),
            cancellationToken);
    }

    /// <summary>The signed-in admin, with the current password stamp.</summary>
    public async Task<ClaimsPrincipal> CreatePrincipalAsync(CancellationToken cancellationToken = default)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, UserName),
                new Claim(ClaimTypes.Role, AdminRole),
                new Claim(StampClaim, await GetStampAsync(cancellationToken)),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(identity);
    }

    /// <summary>
    /// Cookie check on every request: a cookie issued before the password changed is rejected,
    /// so changing the password signs out every other session.
    /// </summary>
    public static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var store = context.HttpContext.RequestServices.GetRequiredService<AdminCredentialStore>();
        var stamp = context.Principal?.FindFirst(StampClaim)?.Value;
        if (stamp != await store.GetStampAsync(context.HttpContext.RequestAborted))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }

    /// <summary>A short fingerprint of the current password hash; it changes whenever the password does.</summary>
    private async Task<string> GetStampAsync(CancellationToken cancellationToken)
    {
        var hash = (await GetPasswordAsync(cancellationToken)).PasswordHash;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hash)))[..16];
    }
}

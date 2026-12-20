namespace WeatherBenchmark.Models;

/// <summary>
/// The admin account, from the "Admin" configuration section. Only the user name is configured:
/// the password lives in the database (Settings, "Admin:Password"); see Services/AdminCredentialStore.
/// </summary>
public class AdminOptions
{
    public const string Section = "Admin";

    /// <summary>The password the admin account starts with. Change it on the Admin page before going live.</summary>
    public const string DefaultPassword = "admin";

    public string UserName { get; set; } = "admin";
}

using System.Threading.RateLimiting;
using Hangfire;
using Hangfire.Dashboard;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WeatherBenchmark.Data;
using WeatherBenchmark.Helpers;
using WeatherBenchmark.Jobs;
using WeatherBenchmark.Models;
using WeatherBenchmark.Services;
using WeatherBenchmark.Sources;
using WeatherBenchmark.Sources.GeoDataUAInfo;
using WeatherBenchmark.Sources.MetNo;
using WeatherBenchmark.Sources.OpenMeteoCom;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("WeatherBenchmark")
    ?? throw new InvalidOperationException("Connection string 'WeatherBenchmark' is missing from appsettings.");

// Add services to the container.
// Every form post must carry an antiforgery token (forms rendered with tag helpers include it).
builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()))
    // No jQuery validation: forms are checked by the browser (required, minlength, ...) and always
    // on the server, so the data-val-* attributes for the jQuery scripts are not needed.
    .AddViewOptions(options => options.HtmlHelperOptions.ClientValidationEnabled = false);

builder.Services.AddDbContext<WeatherBenchmarkDbContext>(options => options.UseSqlServer(connectionString));

// Admin sign-in: one account, kept in a cookie. The password can be changed on the Admin page
// (see AdminCredentialStore for which password applies).
builder.Services.Configure<AdminOptions>(builder.Configuration.GetSection(AdminOptions.Section));
builder.Services.AddScoped<AdminCredentialStore>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";
        options.Cookie.Name = "WeatherBenchmark.Admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        // A cookie from before the last password change is rejected.
        options.Events.OnValidatePrincipal = AdminCredentialStore.ValidatePrincipalAsync;
    });
builder.Services.AddAuthorization();

// At most 5 sign-in attempts per minute from one address, against password guessing.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddSingleton<IApiKeyProvider, ApiKeyProvider>();
builder.Services.AddSingleton<SourceCatalog>();
builder.Services.AddScoped<SettingsStore>();
builder.Services.AddScoped<FrontPageSettings>();
builder.Services.AddScoped<PastForecastQuery>();
builder.Services.AddScoped<ApiCallCounter>();
builder.Services.AddSingleton<GeocodingClient>();

// Weather sources: register each once, as IWeatherSource. The jobs collect current conditions from
// those implementing IWeatherCurrentSource and forecasts from those implementing IWeatherForecastSource.
foreach (var model in new[] { WeatherSource.OpenMeteoEcmwf, WeatherSource.OpenMeteoGfs })
{
    builder.Services.AddSingleton<IWeatherSource>(new OpenMeteoSource(model));
}

// MET Norway (current weather and forecasts). Its terms require a User-Agent with the app name and a contact.
builder.Services.AddSingleton<IWeatherSource>(new MetNoSource(
    builder.Configuration["MetNo:UserAgent"] is { Length: > 0 } userAgent ? userAgent : "WeatherBenchmark/1.0"));

// GeoData UA (forecasts for Ukraine). Needs an API key, set on the Admin page; it reads the key on each call.
builder.Services.AddSingleton<IWeatherSource>(sp => new GeoDataUASource(sp.GetRequiredService<IApiKeyProvider>()));

builder.Services.AddScoped<CurrentConditionsJob>();
builder.Services.AddScoped<ForecastJob>();

// Hangfire keeps its jobs in the same database, in its own "HangFire" schema.
builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(connectionString));
builder.Services.AddHangfireServer();

var app = builder.Build();

// Create or upgrade the database before Hangfire uses it: Hangfire creates its tables, not the database.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<WeatherBenchmarkDbContext>().Database.Migrate();

    // Also creates the admin password (the default one) in Settings when the database has none yet.
    if (await scope.ServiceProvider.GetRequiredService<AdminCredentialStore>().UsesDefaultPasswordAsync())
        app.Logger.LogWarning("The admin password is the built-in default. Change it on the Admin page.");
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

// One culture for every request, so numbers such as 49.9935 are read and shown the same way
// whatever the server's or browser's language.
app.UseRequestLocalization(new RequestLocalizationOptions().SetDefaultCulture("en-US"));

app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Job dashboard at /hangfire, only for requests made on this machine (localhost).
// Behind a reverse proxy on the same machine every request looks local: then also
// require sign-in, or forward the client address (UseForwardedHeaders).
app.UseHangfireDashboard(options: new DashboardOptions
{
    Authorization = [new LocalRequestsOnlyAuthorizationFilter()],
    AppPath = "/Admin",
});

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

// Recurring jobs: each queues one job per active location and source (see CurrentConditionsJob, ForecastJob).
// Hangfire passes its own shutdown token in place of CancellationToken.None.
var recurringJobs = app.Services.GetRequiredService<IRecurringJobManager>();
var utc = new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc };

recurringJobs.AddOrUpdate<CurrentConditionsJob>(
    "collect-current-conditions",
    job => job.QueueAsync(CancellationToken.None),
    Cron.Hourly(),   // every hour, at minute 0
    utc);

recurringJobs.AddOrUpdate<ForecastJob>(
    "collect-forecasts",
    job => job.QueueAsync(CancellationToken.None),
    Cron.Daily(9),   // every day at 09:00 UTC
    utc);

app.Run();

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeatherBenchmark.Models;
using WeatherBenchmark.Services;

namespace WeatherBenchmark.Controllers;

public class AccountController(AdminCredentialStore credentials, ILogger<AccountController> logger) : Controller
{
    public const string AdminRole = AdminCredentialStore.AdminRole;

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginInput());
    }

    [HttpPost]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginInput input, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid)
            return View(input);

        if (!await credentials.VerifyAsync(input.UserName, input.Password, cancellationToken))
        {
            logger.LogWarning("Failed admin sign-in for user name {UserName}.", input.UserName);
            ModelState.AddModelError(string.Empty, "Wrong user name or password.");
            return View(input);
        }

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            await credentials.CreatePrincipalAsync(cancellationToken));

        // Only redirect inside this site, never to a URL from the query string elsewhere.
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Admin");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }
}

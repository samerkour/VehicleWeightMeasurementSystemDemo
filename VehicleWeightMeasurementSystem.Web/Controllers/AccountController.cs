using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Authentication;
using VehicleWeightMeasurementSystem.Web.Models.Account;

namespace VehicleWeightMeasurementSystem.Web.Controllers;

/// <summary>
/// Cookie-based sign-in and sign-out. Credentials are never logged, echoed back
/// to the browser, or stored client-side.
/// </summary>
public sealed class AccountController : Controller
{
    private const string GenericLoginError = "نام کاربری یا رمز عبور نادرست است.";

    private readonly IOptions<AuthenticationSettings> _options;
    private readonly IPasswordHasher<object> _passwordHasher;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        IOptions<AuthenticationSettings> options,
        IPasswordHasher<object> passwordHasher,
        ILogger<AccountController> logger)
    {
        _options = options;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        SetNoStoreHeaders();
        return View(new LoginViewModel
        {
            ReturnUrl = NormalizeReturnUrl(returnUrl)
        });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AuthenticationDefaults.LoginRateLimitPolicy)]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        SetNoStoreHeaders();

        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        model.Username = (model.Username ?? string.Empty).Trim();
        model.ReturnUrl = NormalizeReturnUrl(model.ReturnUrl);

        if (!ModelState.IsValid)
        {
            model.Password = string.Empty;
            return View(model);
        }

        var settings = _options.Value;
        PasswordVerificationResult passwordResult;
        try
        {
            passwordResult = _passwordHasher.VerifyHashedPassword(
                settings,
                settings.PasswordHash,
                model.Password);
        }
        catch (FormatException)
        {
            _logger.LogError("Authentication:PasswordHash is not a valid password hash.");
            model.Password = string.Empty;
            ModelState.AddModelError(string.Empty, GenericLoginError);
            return View(model);
        }

        var usernameMatches = string.Equals(
            AuthenticationSettings.NormalizeUsername(settings.Username),
            AuthenticationSettings.NormalizeUsername(model.Username),
            StringComparison.Ordinal);

        if (!usernameMatches || passwordResult == PasswordVerificationResult.Failed)
        {
            _logger.LogWarning("Login failed.");
            model.Password = string.Empty;
            ModelState.AddModelError(string.Empty, GenericLoginError);
            return View(model);
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, settings.Username.Trim()),
            new Claim(ClaimTypes.NameIdentifier, AuthenticationSettings.NormalizeUsername(settings.Username))
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var properties = new AuthenticationProperties
        {
            IsPersistent = model.RememberMe,
            AllowRefresh = true
        };

        if (model.RememberMe)
        {
            properties.ExpiresUtc = DateTimeOffset.UtcNow.AddDays(settings.RememberMeDays);
        }

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            properties);

        _logger.LogInformation("Login succeeded.");

        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
        {
            return LocalRedirect(model.ReturnUrl);
        }

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        _logger.LogInformation("Logout succeeded.");
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        SetNoStoreHeaders();
        return View();
    }

    private string? NormalizeReturnUrl(string? returnUrl) =>
        !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : null;

    private void SetNoStoreHeaders()
    {
        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        Response.Headers.Pragma = "no-cache";
    }
}

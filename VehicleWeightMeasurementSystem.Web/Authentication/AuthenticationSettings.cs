using System.Text;

namespace VehicleWeightMeasurementSystem.Web.Authentication;

/// <summary>
/// Strongly typed authentication settings. Only an ASP.NET Core Identity
/// password hash is stored in configuration; plaintext passwords never are.
/// </summary>
public sealed class AuthenticationSettings
{
    public const string SectionName = "Authentication";

    public string Username { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>Authentication ticket/cookie lifetime for a normal sign-in.</summary>
    public int CookieExpirationMinutes { get; set; } = 480;

    /// <summary>Lifetime of a persistent "remember me" cookie.</summary>
    public int RememberMeDays { get; set; } = 30;

    public bool SlidingExpiration { get; set; } = true;

    public int LoginAttemptsPerMinute { get; set; } = 5;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Username))
        {
            throw new InvalidOperationException(
                "Authentication:Username is not configured. Set it in the environment-specific " +
                "appsettings JSON file or provide the Authentication__Username environment variable.");
        }

        if (string.IsNullOrWhiteSpace(PasswordHash))
        {
            throw new InvalidOperationException(
                "Authentication:PasswordHash is not configured. Set it in the environment-specific " +
                "appsettings JSON file or provide the Authentication__PasswordHash environment variable.");
        }

        if (CookieExpirationMinutes is < 1 or > 10080)
        {
            throw new InvalidOperationException(
                "Authentication:CookieExpirationMinutes must be between 1 and 10080 minutes.");
        }

        if (RememberMeDays is < 1 or > 3650)
        {
            throw new InvalidOperationException(
                "Authentication:RememberMeDays must be between 1 and 3650 days.");
        }

        if (LoginAttemptsPerMinute is < 1 or > 100)
        {
            throw new InvalidOperationException(
                "Authentication:LoginAttemptsPerMinute must be between 1 and 100.");
        }
    }

    /// <summary>
    /// Normalizes usernames consistently before comparison. Case and surrounding
    /// whitespace are ignored, but the stored value is still used for display.
    /// </summary>
    public static string NormalizeUsername(string? username) =>
        (username ?? string.Empty)
            .Trim()
            .Normalize(NormalizationForm.FormKC)
            .ToLowerInvariant();
}

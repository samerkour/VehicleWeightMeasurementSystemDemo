namespace VehicleWeightMeasurementSystem.Web.Authentication;

/// <summary>
/// A small self-contained response used by the rate limiter when the Login POST
/// endpoint is throttled. It deliberately contains no user or credential data.
/// </summary>
public static class LoginRateLimitResponse
{
    public static async Task WriteAsync(HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        context.Response.Headers.RetryAfter = "60";

        await context.Response.WriteAsync(
            """
            <!DOCTYPE html>
            <html lang="fa" dir="rtl">
            <head>
                <meta charset="utf-8" />
                <meta name="viewport" content="width=device-width, initial-scale=1" />
                <meta name="color-scheme" content="dark" />
                <meta name="robots" content="noindex" />
                <title>ورود موقتاً محدود شد - سامانه توزین خودرو</title>
                <link rel="stylesheet" href="/css/site.css" />
                <link rel="stylesheet" href="/css/auth.css" />
            </head>
            <body class="auth-body">
                <main class="auth-page auth-page--compact">
                    <section class="auth-card" role="alert" aria-labelledby="rate-limit-title">
                        <div class="auth-brand">
                            <span class="auth-logo" aria-hidden="true">⚖</span>
                            <div>
                                <span class="auth-eyebrow">سامانه توزین خودرو</span>
                                <h1 id="rate-limit-title">ورود موقتاً محدود شد</h1>
                            </div>
                        </div>
                        <p class="auth-intro">
                            تعداد تلاش‌های ورود بیش از حد مجاز است. لطفاً یک دقیقه دیگر دوباره تلاش کنید.
                        </p>
                        <a class="auth-submit auth-submit-link" href="/Account/Login">بازگشت به صفحه ورود</a>
                    </section>
                </main>
            </body>
            </html>
            """,
            cancellationToken);
    }
}

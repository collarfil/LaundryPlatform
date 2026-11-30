using System.Threading.RateLimiting;
using Laundry.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Security;

public static class RateLimits
{
    /// <summary>Sign-in, registration, password and 2-step endpoints: 10 attempts per minute per IP address.</summary>
    public const string Auth = "auth";
    /// <summary>Promo-code price checks: 20 per minute per IP (stops code guessing).</summary>
    public const string Quote = "quote";
}

public static class SecurityHardening
{
    public static IServiceCollection AddLaundryRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        // Defaults are deliberately strict; override with RateLimits__AuthPerMinute etc. (e.g. for automated tests).
        var authPerMinute = configuration.GetValue("RateLimits:AuthPerMinute", 10);
        var quotePerMinute = configuration.GetValue("RateLimits:QuotePerMinute", 20);
        var generalPerMinute = configuration.GetValue("RateLimits:GeneralPerMinute", 300);

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = async (ctx, ct) =>
            {
                ctx.HttpContext.Response.Headers.RetryAfter = "60";
                await ctx.HttpContext.Response.WriteAsJsonAsync(
                    new { message = "Too many attempts. Please wait a minute and try again." }, ct);
            };

            static string Ip(HttpContext h) => h.Connection.RemoteIpAddress?.ToString() ?? "unknown";

            o.AddPolicy(RateLimits.Auth, h => RateLimitPartition.GetFixedWindowLimiter(Ip(h),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            o.AddPolicy(RateLimits.Quote, h => RateLimitPartition.GetFixedWindowLimiter(Ip(h),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = quotePerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            // Everything else: generous per-IP ceiling against floods and scraping.
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(h => RateLimitPartition.GetFixedWindowLimiter(Ip(h),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = generalPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        return services;
    }

    /// <summary>
    /// Rejects tokens whose user was deactivated, or whose password/role changed after the token was issued
    /// (security stamp mismatch). This makes sign-out-everywhere instant instead of waiting for token expiry.
    /// </summary>
    public static JwtBearerEvents ValidateSecurityStamp() => new()
    {
        OnTokenValidated = async ctx =>
        {
            var userId = ctx.Principal?.FindFirst(AppClaims.UserId)?.Value;
            var stamp = ctx.Principal?.FindFirst(AppClaims.SecurityStamp)?.Value;
            if (!Guid.TryParse(userId, out var id) || string.IsNullOrEmpty(stamp))
            {
                ctx.Fail("Invalid session.");
                return;
            }

            var db = ctx.HttpContext.RequestServices.GetRequiredService<LaundryDbContext>();
            var user = await db.Users.AsNoTracking()
                .Where(u => u.Id == id)
                .Select(u => new { u.IsActive, u.SecurityStamp })
                .FirstOrDefaultAsync(ctx.HttpContext.RequestAborted);

            if (user is null || !user.IsActive || user.SecurityStamp != stamp)
                ctx.Fail("Session expired. Please sign in again.");
        }
    };

    /// <summary>Standard browser-security headers (the API is consumed by the app, but the payment page is HTML).</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h.XContentTypeOptions = "nosniff";
        h.XFrameOptions = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        h.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
        h.CacheControl = "no-store";
        await next();
    });
}

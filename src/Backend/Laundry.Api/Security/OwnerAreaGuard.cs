using Laundry.Domain.Common;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Security;

/// <summary>Identifies the calling device (app install ID + IP) and bars intruders from the platform-owner area.</summary>
public static class OwnerAreaGuard
{
    public const string DeviceHeader = "X-Device-Id";
    public static readonly TimeSpan BlockDuration = TimeSpan.FromDays(30);

    /// <summary>The app's random install ID, sanitised (letters, digits, dashes; max 64).</summary>
    public static string? DeviceId(HttpContext http)
    {
        var raw = http.Request.Headers[DeviceHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var clean = new string(raw.Where(c => char.IsLetterOrDigit(c) || c == '-').Take(64).ToArray());
        return clean.Length >= 8 ? clean : null;
    }

    public static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();

    public static Task<bool> IsBlockedAsync(LaundryDbContext db, HttpContext http, CancellationToken ct)
    {
        var device = DeviceId(http);
        var ip = Ip(http);
        var now = DateTimeOffset.UtcNow;
        var active = db.BlockedClients.Where(b => b.LiftedAtUtc == null && (b.BlockedUntilUtc == null || b.BlockedUntilUtc > now));

        // Bars follow the DEVICE. Many Nigerian users share one carrier/Wi-Fi IP, so an intruder on the same
        // network must never be able to get the real owner's phone barred. IP addresses are still recorded, and an
        // IP bar applies only to requests that hide their device ID (typical of scripts, never of the real app).
        return device is not null
            ? active.AnyAsync(b => b.DeviceId == device, ct)
            : active.AnyAsync(b => ip != null && b.IpAddress == ip, ct);
    }

    public static void Block(LaundryDbContext db, HttpContext http, string reason)
    {
        db.BlockedClients.Add(new BlockedClient(DeviceId(http), Ip(http), reason, DateTimeOffset.UtcNow, BlockDuration));
        AuditLog.Add(db, http, "owner-area.blocked", $"{reason} (device {DeviceId(http) ?? "unknown"}, IP {Ip(http) ?? "unknown"})", userName: "intruder");
    }

    public static IResult BlockedResult() => Results.Json(new
    {
        code = "DEVICE_BLOCKED",
        message = "This device has been barred from the platform-owner area. The attempt was recorded."
    }, statusCode: StatusCodes.Status403Forbidden);
}

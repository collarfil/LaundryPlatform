using Laundry.Domain.Common;
using Laundry.Infrastructure.Persistence;

namespace Laundry.Api.Security;

/// <summary>Records security-relevant actions (append-only). Saved together with the caller's next SaveChanges.</summary>
public static class AuditLog
{
    public static void Add(LaundryDbContext db, HttpContext http, string action, string details,
        Guid? tenantId = null, Guid? userId = null, string? userName = null)
    {
        var user = http.RequestServices.GetService<CurrentUser>();
        var signedIn = user?.IsAuthenticated == true;
        db.AuditEvents.Add(new AuditEvent(
            tenantId ?? (signedIn ? user!.TenantId : null),
            userId ?? (signedIn ? user!.UserId : null),
            userName ?? (signedIn ? user!.Name : "anonymous"),
            action,
            details,
            http.Connection.RemoteIpAddress?.ToString(),
            DateTimeOffset.UtcNow,
            OwnerAreaGuard.DeviceId(http)));
    }
}

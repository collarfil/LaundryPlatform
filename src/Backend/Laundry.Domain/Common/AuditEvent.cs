namespace Laundry.Domain.Common;

/// <summary>
/// Security / audit trail: who did what sensitive action, when and from where.
/// Append-only: there is no endpoint to edit or delete these records.
/// </summary>
public sealed class AuditEvent : Entity<Guid>
{
    public Guid? TenantId { get; private set; }
    public Guid? UserId { get; private set; }
    public string UserName { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string Details { get; private set; } = string.Empty;
    public string? IpAddress { get; private set; }
    /// <summary>The app's install ID (X-Device-Id header), when known.</summary>
    public string? DeviceId { get; private set; }
    public DateTimeOffset AtUtc { get; private set; }

    private AuditEvent()
    {
    }

    public AuditEvent(Guid? tenantId, Guid? userId, string userName, string action, string details, string? ipAddress, DateTimeOffset atUtc,
        string? deviceId = null)
        : base(Guid.NewGuid())
    {
        DeviceId = string.IsNullOrWhiteSpace(deviceId) ? null : Truncate(deviceId, 64);
        TenantId = tenantId;
        UserId = userId;
        UserName = Truncate(userName, 150);
        Action = Truncate(action, 60);
        Details = Truncate(details, 1000);
        IpAddress = ipAddress is null ? null : Truncate(ipAddress, 64);
        AtUtc = atUtc;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

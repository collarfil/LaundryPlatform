namespace Laundry.Domain.Common;

/// <summary>
/// A device and/or IP address barred from the platform-owner area (e.g. after trying to register a second super admin).
/// Devices are identified by a random install ID the app sends; IPs are recorded too, but only used for the owner area
/// because many Nigerian mobile users share the same carrier IP.
/// </summary>
public sealed class BlockedClient : Entity<Guid>
{
    public string? DeviceId { get; private set; }
    public string? IpAddress { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset BlockedAtUtc { get; private set; }
    public DateTimeOffset? BlockedUntilUtc { get; private set; }
    public DateTimeOffset? LiftedAtUtc { get; private set; }

    private BlockedClient()
    {
    }

    public BlockedClient(string? deviceId, string? ipAddress, string reason, DateTimeOffset atUtc, TimeSpan? duration) : base(Guid.NewGuid())
    {
        DeviceId = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId;
        IpAddress = string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress;
        Reason = reason.Length > 300 ? reason[..300] : reason;
        BlockedAtUtc = atUtc;
        BlockedUntilUtc = duration is null ? null : atUtc.Add(duration.Value);
    }

    public bool IsActive(DateTimeOffset nowUtc) => LiftedAtUtc is null && (BlockedUntilUtc is null || BlockedUntilUtc > nowUtc);

    public void Lift(DateTimeOffset atUtc) => LiftedAtUtc = atUtc;
}

namespace Laundry.Domain.Common;

/// <summary>
/// Marks an entity that belongs to a single laundry business (tenant).
/// Tenant-owned rows are automatically filtered by the current tenant.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

using Laundry.Domain.Common;

namespace Laundry.Domain.Catalog;

/// <summary>A garment or item the business accepts, e.g. "Shirt", "Duvet", "Agbada".</summary>
public sealed class GarmentItem : Entity<Guid>, ITenantOwned
{
    public Guid TenantId { get; set; }
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    private GarmentItem()
    {
    }

    public GarmentItem(Guid id, Guid tenantId, string name, int sortOrder = 0) : base(id)
    {
        TenantId = tenantId;
        Rename(name);
        SortOrder = sortOrder;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Item name is required.", nameof(name));
        Name = name.Trim();
    }

    public void SetActive(bool isActive) => IsActive = isActive;
}

/// <summary>A service type, e.g. "Wash &amp; Iron", "Wash, Starch &amp; Iron", "Dry Clean".</summary>
public sealed class ServiceType : Entity<Guid>, ITenantOwned
{
    public Guid TenantId { get; set; }
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    private ServiceType()
    {
    }

    public ServiceType(Guid id, Guid tenantId, string name, int sortOrder = 0) : base(id)
    {
        TenantId = tenantId;
        Rename(name);
        SortOrder = sortOrder;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Service name is required.", nameof(name));
        Name = name.Trim();
    }

    public void SetActive(bool isActive) => IsActive = isActive;
}

/// <summary>The price of one garment for one service type (the business's price list).</summary>
public sealed class PriceListItem : Entity<Guid>, ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid GarmentItemId { get; private set; }
    public Guid ServiceTypeId { get; private set; }
    public decimal UnitPrice { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private PriceListItem()
    {
    }

    public PriceListItem(Guid id, Guid tenantId, Guid garmentItemId, Guid serviceTypeId, decimal unitPrice, DateTimeOffset atUtc) : base(id)
    {
        if (garmentItemId == Guid.Empty)
            throw new ArgumentException("Garment item is required.", nameof(garmentItemId));
        if (serviceTypeId == Guid.Empty)
            throw new ArgumentException("Service type is required.", nameof(serviceTypeId));

        TenantId = tenantId;
        GarmentItemId = garmentItemId;
        ServiceTypeId = serviceTypeId;
        ChangePrice(unitPrice, atUtc);
    }

    public void ChangePrice(decimal unitPrice, DateTimeOffset atUtc)
    {
        if (unitPrice < 0m)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Price cannot be negative.");
        UnitPrice = decimal.Round(unitPrice, 2, MidpointRounding.AwayFromZero);
        UpdatedAtUtc = atUtc;
    }

    public void SetActive(bool isActive, DateTimeOffset atUtc)
    {
        IsActive = isActive;
        UpdatedAtUtc = atUtc;
    }
}

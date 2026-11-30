using Laundry.Domain.Common;

namespace Laundry.Domain.Tenancy;

public enum BusinessStatus
{
    PendingSubscription = 1,
    Active = 2,
    Suspended = 3,
    SubscriptionExpired = 4
}

/// <summary>
/// A subscribed laundry business (the SaaS tenant). Its Id is the TenantId used everywhere else.
/// </summary>
public sealed class Business : Entity<Guid>
{
    public string Name { get; private set; } = string.Empty;
    public string OwnerName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string PhoneNumber { get; private set; } = string.Empty;
    public string? Address { get; private set; }
    public string? BranchName { get; private set; }
    public string Currency { get; private set; } = "NGN";

    public bool VatEnabled { get; private set; } = true;
    public decimal VatRatePercent { get; private set; } = 7.5m;

    public string InvoicePrefix { get; private set; } = "INV";
    /// <summary>Largest discount (% of subtotal) an attendant may give. Business admins are not limited.</summary>
    public decimal MaxAttendantDiscountPercent { get; private set; } = 10m;
    /// <summary>Last invoice sequence number issued. Incremented atomically in the database.</summary>
    public int LastInvoiceNumber { get; private set; }

    public BusinessStatus Status { get; private set; }
    public string? SuspensionReason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private Business()
    {
    }

    public Business(
        Guid id,
        string name,
        string ownerName,
        string email,
        string phoneNumber,
        DateTimeOffset createdAtUtc) : base(id)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Business name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(ownerName))
            throw new ArgumentException("Owner name is required.", nameof(ownerName));
        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email is required.", nameof(email));
        if (string.IsNullOrWhiteSpace(phoneNumber))
            throw new ArgumentException("Phone number is required.", nameof(phoneNumber));

        Name = name.Trim();
        OwnerName = ownerName.Trim();
        Email = email.Trim().ToLowerInvariant();
        PhoneNumber = phoneNumber.Trim();
        Status = BusinessStatus.PendingSubscription;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public void UpdateProfile(string name, string ownerName, string phoneNumber, string? address, string? branchName, DateTimeOffset atUtc)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Business name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(ownerName))
            throw new ArgumentException("Owner name is required.", nameof(ownerName));
        if (string.IsNullOrWhiteSpace(phoneNumber))
            throw new ArgumentException("Phone number is required.", nameof(phoneNumber));

        Name = name.Trim();
        OwnerName = ownerName.Trim();
        PhoneNumber = phoneNumber.Trim();
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        BranchName = string.IsNullOrWhiteSpace(branchName) ? null : branchName.Trim();
        UpdatedAtUtc = atUtc;
    }

    public void ConfigureTax(bool vatEnabled, decimal vatRatePercent, DateTimeOffset atUtc)
    {
        if (vatRatePercent is < 0m or > 100m)
            throw new ArgumentOutOfRangeException(nameof(vatRatePercent), "VAT rate must be between 0 and 100 percent.");

        VatEnabled = vatEnabled;
        VatRatePercent = decimal.Round(vatRatePercent, 2);
        UpdatedAtUtc = atUtc;
    }

    public void ConfigureDiscountLimit(decimal maxAttendantDiscountPercent, DateTimeOffset atUtc)
    {
        if (maxAttendantDiscountPercent is < 0m or > 100m)
            throw new ArgumentOutOfRangeException(nameof(maxAttendantDiscountPercent), "Discount limit must be between 0 and 100 percent.");
        MaxAttendantDiscountPercent = decimal.Round(maxAttendantDiscountPercent, 2);
        UpdatedAtUtc = atUtc;
    }

    public void ConfigureInvoicePrefix(string prefix, DateTimeOffset atUtc)
    {
        var cleaned = new string((prefix ?? string.Empty).Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (cleaned.Length is 0 or > 10)
            throw new ArgumentException("Invoice prefix must be 1-10 letters or digits.", nameof(prefix));

        InvoicePrefix = cleaned;
        UpdatedAtUtc = atUtc;
    }

    /// <summary>The VAT rate that applies to new invoices (0 when VAT is disabled).</summary>
    public decimal EffectiveVatRatePercent => VatEnabled ? VatRatePercent : 0m;

    public string FormatInvoiceNumber(int sequence) => $"{InvoicePrefix}-{sequence:D6}";

    public void MarkSubscriptionActive(DateTimeOffset atUtc)
    {
        // Payment never lifts a suspension imposed by the platform owner.
        if (Status == BusinessStatus.Suspended)
            return;

        Status = BusinessStatus.Active;
        UpdatedAtUtc = atUtc;
    }

    /// <summary>Called by the expiry job when the paid year runs out (no effect on a suspended business).</summary>
    public void MarkSubscriptionExpired(DateTimeOffset atUtc)
    {
        if (Status != BusinessStatus.Active)
            return;

        Status = BusinessStatus.SubscriptionExpired;
        UpdatedAtUtc = atUtc;
    }

    public void Suspend(string? reason, DateTimeOffset atUtc)
    {
        Status = BusinessStatus.Suspended;
        SuspensionReason = string.IsNullOrWhiteSpace(reason) ? "Suspended by platform administrator." : reason.Trim();
        UpdatedAtUtc = atUtc;
    }

    public void Reactivate(bool hasActiveSubscription, DateTimeOffset atUtc)
    {
        Status = hasActiveSubscription ? BusinessStatus.Active : BusinessStatus.PendingSubscription;
        SuspensionReason = null;
        UpdatedAtUtc = atUtc;
    }
}

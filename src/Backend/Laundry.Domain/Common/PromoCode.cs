namespace Laundry.Domain.Common;

public enum DiscountType
{
    Percent = 1,
    FixedAmount = 2
}

/// <summary>A subscription promotion created by the super admin (e.g. LAUNCH50 = 50% off the first year).</summary>
public sealed class PromoCode : Entity<Guid>
{
    /// <summary>Gateways reject tiny charges; anything that would go below this should be complimentary access instead.</summary>
    public const decimal MinimumChargeAmount = 100m;

    public string Code { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public DiscountType DiscountType { get; private set; }
    public decimal Value { get; private set; }
    public DateTimeOffset? ValidFromUtc { get; private set; }
    public DateTimeOffset? ValidUntilUtc { get; private set; }
    public int? MaxRedemptions { get; private set; }
    public int RedemptionCount { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private PromoCode()
    {
    }

    public PromoCode(Guid id, string code, string description, DiscountType type, decimal value,
        DateTimeOffset? validFromUtc, DateTimeOffset? validUntilUtc, int? maxRedemptions, DateTimeOffset createdAtUtc) : base(id)
    {
        CreatedAtUtc = createdAtUtc;
        IsActive = true;
        Update(code, description, type, value, validFromUtc, validUntilUtc, maxRedemptions);
    }

    public static string Normalize(string code) => new((code ?? "").Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    public void Update(string code, string description, DiscountType type, decimal value,
        DateTimeOffset? validFromUtc, DateTimeOffset? validUntilUtc, int? maxRedemptions)
    {
        var normalized = Normalize(code);
        if (normalized.Length is < 3 or > 30)
            throw new ArgumentException("Promo code must be 3-30 letters or digits.", nameof(code));
        if (value <= 0m)
            throw new ArgumentOutOfRangeException(nameof(value), "Discount must be greater than zero.");
        if (type == DiscountType.Percent && value >= 100m)
            throw new ArgumentOutOfRangeException(nameof(value), "A percentage discount must be below 100%. Use complimentary access for free accounts.");
        if (validFromUtc is not null && validUntilUtc is not null && validUntilUtc <= validFromUtc)
            throw new ArgumentException("End date must be after the start date.", nameof(validUntilUtc));
        if (maxRedemptions is <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxRedemptions), "Usage limit must be at least 1.");

        Code = normalized;
        Description = string.IsNullOrWhiteSpace(description) ? normalized : description.Trim();
        DiscountType = type;
        Value = decimal.Round(value, 2);
        ValidFromUtc = validFromUtc;
        ValidUntilUtc = validUntilUtc;
        MaxRedemptions = maxRedemptions;
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    /// <summary>Null when usable; otherwise the reason it cannot be used.</summary>
    public string? WhyNotUsable(DateTimeOffset nowUtc)
    {
        if (!IsActive) return "This promo code is no longer active.";
        if (ValidFromUtc is { } from && nowUtc < from) return "This promo code is not valid yet.";
        if (ValidUntilUtc is { } until && nowUtc > until) return "This promo code has expired.";
        if (MaxRedemptions is { } max && RedemptionCount >= max) return "This promo code has been fully used.";
        return null;
    }

    /// <summary>Discount on a price. The final charge never drops below <see cref="MinimumChargeAmount"/>.</summary>
    public decimal DiscountOn(decimal price)
    {
        var discount = DiscountType == DiscountType.Percent
            ? decimal.Round(price * Value / 100m, 2, MidpointRounding.AwayFromZero)
            : Value;
        return Math.Max(0m, Math.Min(discount, price - MinimumChargeAmount));
    }

    /// <summary>Set from the number of verified payments that used this code (idempotent, safe under retries).</summary>
    public void SyncRedemptionCount(int verifiedUses) => RedemptionCount = verifiedUses;
}

namespace Laundry.Domain.Common;

public sealed class SubscriptionPlan : AggregateRoot<Guid>
{
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public int DurationInYears { get; private set; }
    public Money YearlyPrice { get; private set; } = Money.Zero();
    public bool IsActive { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private SubscriptionPlan()
    {
    }

    public SubscriptionPlan(
        Guid id,
        string code,
        string name,
        Money yearlyPrice,
        DateTimeOffset updatedAtUtc,
        int durationInYears = 1,
        bool isActive = true) : base(id)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Plan code is required.", nameof(code));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Plan name is required.", nameof(name));
        if (durationInYears <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationInYears), "Duration in years must be positive.");

        Code = code.Trim().ToUpperInvariant();
        Name = name.Trim();
        YearlyPrice = yearlyPrice ?? throw new ArgumentNullException(nameof(yearlyPrice));
        DurationInYears = durationInYears;
        IsActive = isActive;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void UpdateYearlyPrice(Money newYearlyPrice, DateTimeOffset updatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(newYearlyPrice);
        if (newYearlyPrice.Amount < 0m)
            throw new ArgumentOutOfRangeException(nameof(newYearlyPrice), "Price cannot be negative.");

        if (YearlyPrice == newYearlyPrice)
            return;

        var previous = YearlyPrice;
        YearlyPrice = newYearlyPrice;
        UpdatedAtUtc = updatedAtUtc;

        RaiseDomainEvent(new SubscriptionPlanPriceUpdatedDomainEvent(
            Id,
            Code,
            previous,
            newYearlyPrice,
            updatedAtUtc));
    }

    public void SetActive(bool isActive, DateTimeOffset updatedAtUtc)
    {
        IsActive = isActive;
        UpdatedAtUtc = updatedAtUtc;
    }
}
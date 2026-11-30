namespace Laundry.Domain.Common;

public sealed class TenantSubscription : AggregateRoot<Guid>
{
    public Guid TenantId { get; private set; }
    public Guid? SubscriptionPlanId { get; private set; }
    public SubscriptionStatus Status { get; private set; }
    public bool IsLifetimeFree { get; private set; }
    public DateTimeOffset? CurrentPeriodStartUtc { get; private set; }
    public DateTimeOffset? CurrentPeriodEndUtc { get; private set; }
    public string? LastPaymentReference { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private TenantSubscription()
    {
    }

    public TenantSubscription(
        Guid id,
        Guid tenantId,
        SubscriptionStatus status,
        DateTimeOffset updatedAtUtc,
        bool isLifetimeFree = false,
        Guid? subscriptionPlanId = null,
        DateTimeOffset? currentPeriodStartUtc = null,
        DateTimeOffset? currentPeriodEndUtc = null,
        string? lastPaymentReference = null) : base(id)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));

        TenantId = tenantId;
        SubscriptionPlanId = subscriptionPlanId;
        IsLifetimeFree = isLifetimeFree;
        Status = isLifetimeFree ? SubscriptionStatus.LifetimeFree : status;
        CurrentPeriodStartUtc = currentPeriodStartUtc;
        CurrentPeriodEndUtc = currentPeriodEndUtc;
        LastPaymentReference = string.IsNullOrWhiteSpace(lastPaymentReference) ? null : lastPaymentReference.Trim();
        UpdatedAtUtc = updatedAtUtc;
    }

    public static TenantSubscription CreateLifetimeFree(Guid id, Guid tenantId, DateTimeOffset createdAtUtc)
    {
        var sub = new TenantSubscription(
            id: id,
            tenantId: tenantId,
            status: SubscriptionStatus.LifetimeFree,
            updatedAtUtc: createdAtUtc,
            isLifetimeFree: true,
            subscriptionPlanId: null,
            currentPeriodStartUtc: createdAtUtc,
            currentPeriodEndUtc: null,
            lastPaymentReference: "LIFETIME-FREE-OWNER");

        sub.RaiseDomainEvent(new SubscriptionActivatedDomainEvent(
            tenantId,
            sub.Id,
            "OWNER_GRANT",
            sub.LastPaymentReference!,
            null,
            true,
            createdAtUtc));

        return sub;
    }

    public void ActivateYearlyTerm(
        Guid planId,
        int durationInYears,
        string paymentReference,
        string provider,
        DateTimeOffset paidAtUtc)
    {
        if (IsLifetimeFree)
        {
            Status = SubscriptionStatus.LifetimeFree;
            LastPaymentReference = paymentReference;
            UpdatedAtUtc = paidAtUtc;
            return;
        }

        if (planId == Guid.Empty)
            throw new ArgumentException("PlanId is required.", nameof(planId));
        if (durationInYears <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationInYears));
        if (string.IsNullOrWhiteSpace(paymentReference))
            throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        if (string.IsNullOrWhiteSpace(provider))
            throw new ArgumentException("Payment provider is required.", nameof(provider));

        SubscriptionPlanId = planId;

        var startUtc = CurrentPeriodEndUtc.HasValue && CurrentPeriodEndUtc.Value > paidAtUtc
            ? CurrentPeriodEndUtc.Value
            : paidAtUtc;

        CurrentPeriodStartUtc = startUtc;
        CurrentPeriodEndUtc = startUtc.AddYears(durationInYears);
        LastPaymentReference = paymentReference.Trim();
        Status = SubscriptionStatus.Active;
        UpdatedAtUtc = paidAtUtc;

        RaiseDomainEvent(new SubscriptionActivatedDomainEvent(
            TenantId,
            Id,
            provider.Trim().ToUpperInvariant(),
            LastPaymentReference,
            CurrentPeriodEndUtc,
            false,
            paidAtUtc));
    }

    /// <summary>Platform owner grants permanent free access (e.g. the owner's own laundry). Only the super admin can do this.</summary>
    public void GrantLifetimeFree(DateTimeOffset atUtc)
    {
        IsLifetimeFree = true;
        Status = SubscriptionStatus.LifetimeFree;
        LastPaymentReference = "COMPLIMENTARY";
        CurrentPeriodStartUtc ??= atUtc;
        UpdatedAtUtc = atUtc;

        RaiseDomainEvent(new SubscriptionActivatedDomainEvent(TenantId, Id, "OWNER_GRANT", "COMPLIMENTARY", null, true, atUtc));
    }

    /// <summary>Removes complimentary access. Any paid period that is still running is honoured.</summary>
    public void RevokeLifetimeFree(DateTimeOffset atUtc)
    {
        if (!IsLifetimeFree) return;
        IsLifetimeFree = false;
        Status = CurrentPeriodEndUtc is { } end && end > atUtc && SubscriptionPlanId is not null
            ? SubscriptionStatus.Active
            : SubscriptionStatus.PendingPayment;
        UpdatedAtUtc = atUtc;
    }

    public void MarkExpired(DateTimeOffset checkedAtUtc)
    {
        if (IsLifetimeFree)
        {
            Status = SubscriptionStatus.LifetimeFree;
            return;
        }

        Status = SubscriptionStatus.Expired;
        UpdatedAtUtc = checkedAtUtc;
    }

    public bool HasActiveAccess(DateTimeOffset nowUtc)
    {
        if (IsLifetimeFree || Status == SubscriptionStatus.LifetimeFree)
            return true;

        return Status == SubscriptionStatus.Active
               && CurrentPeriodEndUtc.HasValue
               && CurrentPeriodEndUtc.Value > nowUtc;
    }
}
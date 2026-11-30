namespace Laundry.Domain.Common;

public sealed class SubscriptionPayment : Entity<Guid>
{
    public Guid TenantId { get; private set; }
    public Guid SubscriptionPlanId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string PaymentReference { get; private set; } = string.Empty;
    public string? ProviderTransactionId { get; private set; }
    public Money ExpectedAmount { get; private set; } = Money.Zero();
    public Money? VerifiedAmount { get; private set; }
    public bool IsVerifiedAndPaid { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? VerifiedAtUtc { get; private set; }
    public string? PromoCode { get; private set; }
    public decimal DiscountAmount { get; private set; }

    private SubscriptionPayment()
    {
    }

    public SubscriptionPayment(
        Guid id,
        Guid tenantId,
        Guid subscriptionPlanId,
        string provider,
        string paymentReference,
        Money expectedAmount,
        DateTimeOffset createdAtUtc,
        string? promoCode = null,
        decimal discountAmount = 0m) : base(id)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId is required.", nameof(tenantId));
        if (subscriptionPlanId == Guid.Empty)
            throw new ArgumentException("SubscriptionPlanId is required.", nameof(subscriptionPlanId));
        if (string.IsNullOrWhiteSpace(provider))
            throw new ArgumentException("Payment provider is required.", nameof(provider));
        if (string.IsNullOrWhiteSpace(paymentReference))
            throw new ArgumentException("Payment reference is required.", nameof(paymentReference));

        TenantId = tenantId;
        SubscriptionPlanId = subscriptionPlanId;
        Provider = provider.Trim().ToUpperInvariant();
        PaymentReference = paymentReference.Trim();
        ExpectedAmount = expectedAmount ?? throw new ArgumentNullException(nameof(expectedAmount));
        CreatedAtUtc = createdAtUtc;
        PromoCode = string.IsNullOrWhiteSpace(promoCode) ? null : promoCode;
        DiscountAmount = discountAmount;
    }

    public void AttachProviderTransaction(string? providerTransactionId)
    {
        if (!string.IsNullOrWhiteSpace(providerTransactionId))
            ProviderTransactionId = providerTransactionId.Trim();
    }

    public void MarkVerifiedPaid(string providerTransactionId, Money verifiedAmount, DateTimeOffset verifiedAtUtc)
    {
        if (IsVerifiedAndPaid)
            return;

        ArgumentNullException.ThrowIfNull(verifiedAmount);

        if (!string.Equals(verifiedAmount.Currency, ExpectedAmount.Currency, StringComparison.OrdinalIgnoreCase)
            || verifiedAmount.Amount < ExpectedAmount.Amount)
        {
            MarkFailed(
                $"Amount/currency mismatch. Expected {ExpectedAmount.Amount:N2} {ExpectedAmount.Currency}, got {verifiedAmount.Amount:N2} {verifiedAmount.Currency}.",
                verifiedAtUtc);
            return;
        }

        ProviderTransactionId = string.IsNullOrWhiteSpace(providerTransactionId)
            ? ProviderTransactionId
            : providerTransactionId.Trim();
        VerifiedAmount = verifiedAmount;
        IsVerifiedAndPaid = true;
        FailureReason = null;
        VerifiedAtUtc = verifiedAtUtc;
    }

    public void MarkFailed(string reason, DateTimeOffset checkedAtUtc)
    {
        if (IsVerifiedAndPaid)
            return;

        IsVerifiedAndPaid = false;
        FailureReason = string.IsNullOrWhiteSpace(reason) ? "Payment verification failed." : reason.Trim();
        VerifiedAtUtc = checkedAtUtc;
    }
}
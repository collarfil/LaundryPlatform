using Laundry.Domain.Common;

namespace Laundry.Domain.UnitTests;

public class SubscriptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void New_subscription_has_no_access_until_activated_by_verified_payment()
    {
        var sub = new TenantSubscription(Guid.NewGuid(), Guid.NewGuid(), SubscriptionStatus.PendingPayment, Now);
        Assert.False(sub.HasActiveAccess(Now));

        sub.ActivateYearlyTerm(Guid.NewGuid(), 1, "REF-1", "PAYSTACK", Now);
        Assert.True(sub.HasActiveAccess(Now.AddMonths(11)));
        Assert.False(sub.HasActiveAccess(Now.AddYears(1).AddDays(1)));
    }

    [Fact]
    public void Early_renewal_extends_from_current_period_end()
    {
        var sub = new TenantSubscription(Guid.NewGuid(), Guid.NewGuid(), SubscriptionStatus.PendingPayment, Now);
        sub.ActivateYearlyTerm(Guid.NewGuid(), 1, "REF-1", "PAYSTACK", Now);
        sub.ActivateYearlyTerm(Guid.NewGuid(), 1, "REF-2", "PAYSTACK", Now.AddMonths(10));
        Assert.Equal(Now.AddYears(2), sub.CurrentPeriodEndUtc);
    }

    [Fact]
    public void Underpaid_subscription_payment_is_not_marked_paid()
    {
        var payment = new SubscriptionPayment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "PAYSTACK", "REF", new Money(50000m), Now);
        payment.MarkVerifiedPaid("tx", new Money(100m), Now);
        Assert.False(payment.IsVerifiedAndPaid);
        Assert.NotNull(payment.FailureReason);
    }
}

using Laundry.Domain.Common;
using Laundry.Domain.Invoices;

namespace Laundry.Domain.UnitTests;

public class PromotionTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly Actor Cashier = new(Guid.NewGuid(), "Attendant 01");

    [Fact]
    public void Invoice_discount_is_applied_before_vat()
    {
        var invoice = Invoice.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "INV-000001", Guid.NewGuid(), "John", "0803",
            [new InvoiceLineDraft(Guid.NewGuid(), "Shirt", Guid.NewGuid(), "Wash & Iron", 10, 400m)],
            7.5m, Cashier, Now, discountAmount: 400m, discountReason: "Loyal customer");

        Assert.Equal(4000m, invoice.Subtotal);
        Assert.Equal(3600m, invoice.NetSales);
        Assert.Equal(270m, invoice.VatAmount);      // 7.5% of 3,600
        Assert.Equal(3870m, invoice.GrandTotal);
    }

    [Fact]
    public void Discount_cannot_exceed_subtotal()
    {
        Assert.Throws<InvalidOperationException>(() => Invoice.Create(Guid.NewGuid(), Guid.NewGuid(), 1, "INV-1", Guid.NewGuid(), "A", "0803",
            [new InvoiceLineDraft(Guid.NewGuid(), "Shirt", Guid.NewGuid(), "W", 1, 400m)], 7.5m, Cashier, Now, discountAmount: 500m));
    }

    [Fact]
    public void Percent_promo_discounts_subscription_price()
    {
        var promo = new PromoCode(Guid.NewGuid(), "launch-50", "Launch offer", DiscountType.Percent, 50m, null, Now.AddDays(30), 100, Now);
        Assert.Equal("LAUNCH50", promo.Code);
        Assert.Null(promo.WhyNotUsable(Now));
        Assert.Equal(25_000m, promo.DiscountOn(50_000m));
    }

    [Fact]
    public void Fixed_promo_never_drops_charge_below_minimum()
    {
        var promo = new PromoCode(Guid.NewGuid(), "BIG", "", DiscountType.FixedAmount, 60_000m, null, null, null, Now);
        Assert.Equal(50_000m - PromoCode.MinimumChargeAmount, promo.DiscountOn(50_000m));
    }

    [Fact]
    public void Promo_respects_expiry_and_usage_limit()
    {
        var promo = new PromoCode(Guid.NewGuid(), "ONCE", "", DiscountType.Percent, 10m, null, Now.AddDays(1), 1, Now);
        promo.SyncRedemptionCount(1);
        Assert.NotNull(promo.WhyNotUsable(Now));
        var expired = new PromoCode(Guid.NewGuid(), "OLD", "", DiscountType.Percent, 10m, null, Now.AddDays(-1), null, Now.AddDays(-10));
        Assert.Equal("This promo code has expired.", expired.WhyNotUsable(Now));
    }

    [Fact]
    public void Hundred_percent_promo_is_not_allowed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PromoCode(Guid.NewGuid(), "FREE", "", DiscountType.Percent, 100m, null, null, null, Now));
    }

    [Fact]
    public void Complimentary_access_never_expires_and_can_be_revoked()
    {
        var sub = new TenantSubscription(Guid.NewGuid(), Guid.NewGuid(), SubscriptionStatus.PendingPayment, Now);
        sub.GrantLifetimeFree(Now);
        Assert.True(sub.HasActiveAccess(Now.AddYears(20)));

        sub.RevokeLifetimeFree(Now);
        Assert.False(sub.HasActiveAccess(Now));
        Assert.Equal(SubscriptionStatus.PendingPayment, sub.Status);
    }
}

namespace Laundry.Domain.Common;

public enum SubscriptionStatus
{
    PendingPayment = 1,
    Active = 2,
    PastDue = 3,
    Expired = 4,
    LifetimeFree = 5,
    Cancelled = 6
}
namespace Laundry.Domain.Common;

public sealed record SubscriptionPlanPriceUpdatedDomainEvent(
    Guid PlanId,
    string PlanCode,
    Money PreviousYearlyPrice,
    Money NewYearlyPrice,
    DateTimeOffset OccurredAtUtc) : DomainEvent(OccurredAtUtc);

public sealed record SubscriptionActivatedDomainEvent(
    Guid TenantId,
    Guid SubscriptionId,
    string Provider,
    string PaymentReference,
    DateTimeOffset? PeriodEndUtc,
    bool IsLifetimeFree,
    DateTimeOffset OccurredAtUtc) : DomainEvent(OccurredAtUtc);
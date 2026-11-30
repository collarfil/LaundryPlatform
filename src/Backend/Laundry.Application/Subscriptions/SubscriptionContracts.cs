using Laundry.Domain.Common;

namespace Laundry.Application.Subscriptions;

public sealed record UpdateSubscriptionPlanPriceCommand(
    string PlanCode,
    decimal NewYearlyPriceAmount,
    string Currency,
    DateTimeOffset UpdatedAtUtc);

public sealed record StartSubscriptionCheckoutCommand(
    Guid TenantId,
    string PlanCode,
    string Provider,
    string CustomerEmail,
    string CustomerPhone,
    string CustomerName,
    string CallbackUrl,
    DateTimeOffset RequestedAtUtc,
    Money? ChargeAmount = null);

public sealed record StartSubscriptionCheckoutResult(
    bool IsLifetimeFree,
    string Status,
    string? PaymentReference,
    string? AuthorizationUrl,
    DateTimeOffset? CurrentPeriodEndUtc);

public sealed record VerifySubscriptionPaymentCommand(
    string Provider,
    string PaymentReference,
    DateTimeOffset CheckedAtUtc);

public sealed record VerifySubscriptionPaymentResult(
    bool Succeeded,
    string Status,
    string PaymentReference,
    DateTimeOffset? CurrentPeriodEndUtc,
    string? FailureReason = null);
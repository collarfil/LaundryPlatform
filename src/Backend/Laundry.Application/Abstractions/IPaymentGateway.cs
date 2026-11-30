using Laundry.Domain.Common;

namespace Laundry.Application.Abstractions;

public sealed record PaymentInitializationRequest(
    string PaymentReference,
    Guid TenantId,
    string CustomerEmail,
    string CustomerPhone,
    string CustomerName,
    Money Amount,
    string CallbackUrl,
    string Description
);

public sealed record PaymentInitializationResult(
    bool Succeeded,
    string Provider,
    string PaymentReference,
    string AuthorizationUrl,
    string? ProviderTransactionId = null,
    string? ErrorMessage = null
);

public sealed record PaymentVerificationResult(
    bool IsVerifiedAndPaid,
    string Provider,
    string PaymentReference,
    string ProviderTransactionId,
    Money PaidAmount,
    DateTimeOffset PaidAtUtc,
    string? FailureReason = null
);

public interface IPaymentGateway
{
    string ProviderName { get; }

    Task<PaymentInitializationResult> InitializeAsync(
        PaymentInitializationRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentVerificationResult> VerifyTransactionAsync(
        string paymentReference,
        CancellationToken cancellationToken = default);

    bool IsWebhookSignatureValid(string rawBody, string signatureHeader);
}
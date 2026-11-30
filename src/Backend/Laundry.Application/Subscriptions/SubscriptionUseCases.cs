using Laundry.Application;
using Laundry.Application.Abstractions;
using Laundry.Domain.Common;

namespace Laundry.Application.Subscriptions;

public sealed class SubscriptionUseCases
{
    private readonly ISubscriptionRepository _subscriptionRepository;
    private readonly IReadOnlyDictionary<string, IPaymentGateway> _gateways;
    private readonly IUnitOfWork _unitOfWork;

    public SubscriptionUseCases(
        ISubscriptionRepository subscriptionRepository,
        IEnumerable<IPaymentGateway> gateways,
        IUnitOfWork unitOfWork)
    {
        _subscriptionRepository = subscriptionRepository ?? throw new ArgumentNullException(nameof(subscriptionRepository));
        _gateways = (gateways ?? throw new ArgumentNullException(nameof(gateways)))
            .ToDictionary(g => g.ProviderName.Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase);
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task UpdatePlanPriceAsync(
        UpdateSubscriptionPlanPriceCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var plan = await _subscriptionRepository.GetActivePlanByCodeAsync(command.PlanCode, cancellationToken)
            ?? throw new InvalidOperationException($"Subscription plan '{command.PlanCode}' was not found.");

        var newPrice = new Money(command.NewYearlyPriceAmount, command.Currency);
        plan.UpdateYearlyPrice(newPrice, command.UpdatedAtUtc);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<StartSubscriptionCheckoutResult> StartCheckoutAsync(
        StartSubscriptionCheckoutCommand command,
        TenantSubscription subscription,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(subscription);

        if (subscription.IsLifetimeFree || subscription.Status == SubscriptionStatus.LifetimeFree)
        {
            return new StartSubscriptionCheckoutResult(
                IsLifetimeFree: true,
                Status: SubscriptionStatus.LifetimeFree.ToString(),
                PaymentReference: subscription.LastPaymentReference,
                AuthorizationUrl: null,
                CurrentPeriodEndUtc: null);
        }

        var plan = await _subscriptionRepository.GetActivePlanByCodeAsync(command.PlanCode, cancellationToken)
            ?? throw new InvalidOperationException($"Active subscription plan '{command.PlanCode}' not found.");

        var providerKey = command.Provider.Trim().ToUpperInvariant();
        if (!_gateways.TryGetValue(providerKey, out var gateway))
            throw new InvalidOperationException($"Unsupported payment provider '{command.Provider}'.");

        var reference = $"LND-SUB-{command.TenantId:N}"[..22] + "-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        var initResult = await gateway.InitializeAsync(
            new PaymentInitializationRequest(
                PaymentReference: reference,
                TenantId: command.TenantId,
                CustomerEmail: command.CustomerEmail,
                CustomerPhone: command.CustomerPhone,
                CustomerName: command.CustomerName,
                Amount: command.ChargeAmount ?? plan.YearlyPrice, // discounted when a promo code applies
                CallbackUrl: command.CallbackUrl,
                Description: $"{plan.Name} ({plan.DurationInYears} yr)"),
            cancellationToken);

        if (!initResult.Succeeded)
        {
            return new StartSubscriptionCheckoutResult(
                IsLifetimeFree: false,
                Status: SubscriptionStatus.PendingPayment.ToString(),
                PaymentReference: reference,
                AuthorizationUrl: null,
                CurrentPeriodEndUtc: subscription.CurrentPeriodEndUtc);
        }

        return new StartSubscriptionCheckoutResult(
            IsLifetimeFree: false,
            Status: SubscriptionStatus.PendingPayment.ToString(),
            PaymentReference: reference,
            AuthorizationUrl: initResult.AuthorizationUrl,
            CurrentPeriodEndUtc: subscription.CurrentPeriodEndUtc);
    }

    public async Task<VerifySubscriptionPaymentResult> VerifyAndActivateAsync(
        VerifySubscriptionPaymentCommand command,
        TenantSubscription subscription,
        SubscriptionPayment paymentRecord,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(subscription);
        ArgumentNullException.ThrowIfNull(paymentRecord);

        if (subscription.IsLifetimeFree || subscription.Status == SubscriptionStatus.LifetimeFree)
        {
            return new VerifySubscriptionPaymentResult(
                Succeeded: true,
                Status: SubscriptionStatus.LifetimeFree.ToString(),
                PaymentReference: paymentRecord.PaymentReference,
                CurrentPeriodEndUtc: null);
        }

        if (await _subscriptionRepository.IsReferenceProcessedAsync(paymentRecord.PaymentReference, cancellationToken))
        {
            return new VerifySubscriptionPaymentResult(
                Succeeded: subscription.HasActiveAccess(command.CheckedAtUtc),
                Status: subscription.Status.ToString(),
                PaymentReference: paymentRecord.PaymentReference,
                CurrentPeriodEndUtc: subscription.CurrentPeriodEndUtc);
        }

        var providerKey = command.Provider.Trim().ToUpperInvariant();
        if (!_gateways.TryGetValue(providerKey, out var gateway))
            throw new InvalidOperationException($"Unsupported payment provider '{command.Provider}'.");

        // Use the plan the customer actually paid for (not a hard-coded plan code).
        var plan = await _subscriptionRepository.GetPlanByIdAsync(paymentRecord.SubscriptionPlanId, cancellationToken);
        var durationYears = plan?.DurationInYears ?? 1;

        var verification = await gateway.VerifyTransactionAsync(paymentRecord.PaymentReference, cancellationToken);
        if (!verification.IsVerifiedAndPaid)
        {
            paymentRecord.MarkFailed(verification.FailureReason ?? "Gateway verification failed.", command.CheckedAtUtc);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new VerifySubscriptionPaymentResult(
                Succeeded: false,
                Status: subscription.Status.ToString(),
                PaymentReference: paymentRecord.PaymentReference,
                CurrentPeriodEndUtc: subscription.CurrentPeriodEndUtc,
                FailureReason: paymentRecord.FailureReason);
        }

        paymentRecord.MarkVerifiedPaid(
            verification.ProviderTransactionId,
            verification.PaidAmount,
            verification.PaidAtUtc);

        if (!paymentRecord.IsVerifiedAndPaid)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return new VerifySubscriptionPaymentResult(
                Succeeded: false,
                Status: subscription.Status.ToString(),
                PaymentReference: paymentRecord.PaymentReference,
                CurrentPeriodEndUtc: subscription.CurrentPeriodEndUtc,
                FailureReason: paymentRecord.FailureReason);
        }

        subscription.ActivateYearlyTerm(
            planId: paymentRecord.SubscriptionPlanId,
            durationInYears: durationYears,
            paymentReference: paymentRecord.PaymentReference,
            provider: providerKey,
            paidAtUtc: verification.PaidAtUtc);

        await _subscriptionRepository.RecordProcessedReferenceAsync(
            paymentRecord.PaymentReference,
            providerKey,
            command.CheckedAtUtc,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new VerifySubscriptionPaymentResult(
            Succeeded: true,
            Status: subscription.Status.ToString(),
            PaymentReference: paymentRecord.PaymentReference,
            CurrentPeriodEndUtc: subscription.CurrentPeriodEndUtc);
    }
}
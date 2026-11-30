using Laundry.Application.Abstractions;
using Laundry.Domain.Common;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Infrastructure.Persistence.Repositories;

public sealed class SubscriptionRepository(LaundryDbContext dbContext) : ISubscriptionRepository
{
    public Task<SubscriptionPlan?> GetActivePlanByCodeAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        return dbContext.SubscriptionPlans
            .FirstOrDefaultAsync(x => x.IsActive && x.Code == normalized, cancellationToken);
    }

    public async Task<IReadOnlyList<SubscriptionPlan>> GetAllPlansAsync(
        CancellationToken cancellationToken = default) =>
        await dbContext.SubscriptionPlans
            .OrderBy(x => x.DurationInYears)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

    public async Task AddPlanAsync(
        SubscriptionPlan plan,
        CancellationToken cancellationToken = default) =>
        await dbContext.SubscriptionPlans.AddAsync(plan, cancellationToken);

    public Task<bool> IsReferenceProcessedAsync(
        string paymentReference,
        CancellationToken cancellationToken = default)
    {
        var normalized = paymentReference.Trim();
        return dbContext.SubscriptionPayments
            .AnyAsync(x => x.PaymentReference == normalized && x.IsVerifiedAndPaid, cancellationToken);
    }

    public async Task RecordProcessedReferenceAsync(
        string paymentReference,
        string provider,
        DateTimeOffset processedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var normalizedRef = paymentReference.Trim();
        var existing = await dbContext.SubscriptionPayments
            .FirstOrDefaultAsync(x => x.PaymentReference == normalizedRef, cancellationToken);

        if (existing is null)
            return;

        if (!string.IsNullOrWhiteSpace(provider))
            existing.AttachProviderTransaction(existing.ProviderTransactionId);

        if (!existing.IsVerifiedAndPaid && existing.VerifiedAmount is not null)
        {
            existing.MarkVerifiedPaid(
                existing.ProviderTransactionId ?? string.Empty,
                existing.VerifiedAmount,
                processedAtUtc);
        }
    }

    public Task<SubscriptionPlan?> GetPlanByIdAsync(Guid planId, CancellationToken cancellationToken = default) =>
        dbContext.SubscriptionPlans
            .FirstOrDefaultAsync(x => x.Id == planId, cancellationToken);

    public Task<IReadOnlyList<SubscriptionPlan>> GetActivePlansAsync(CancellationToken cancellationToken = default) =>
        dbContext.SubscriptionPlans
            .Where(x => x.IsActive)
            .OrderBy(x => x.DurationInYears)
            .ToListAsync(cancellationToken)
            .ContinueWith(t => (IReadOnlyList<SubscriptionPlan>)t.Result, cancellationToken);

    public Task<TenantSubscription?> GetSubscriptionByTenantIdAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default) =>
        dbContext.TenantSubscriptions
            .FirstOrDefaultAsync(x => x.TenantId == tenantId, cancellationToken);

    public async Task AddSubscriptionAsync(
        TenantSubscription subscription,
        CancellationToken cancellationToken = default) =>
        await dbContext.TenantSubscriptions.AddAsync(subscription, cancellationToken);

    public Task<SubscriptionPayment?> GetPaymentByReferenceAsync(
        string reference,
        CancellationToken cancellationToken = default)
    {
        var normalized = reference.Trim();
        return dbContext.SubscriptionPayments
            .FirstOrDefaultAsync(x => x.PaymentReference == normalized, cancellationToken);
    }

    public async Task AddPaymentAsync(
        SubscriptionPayment payment,
        CancellationToken cancellationToken = default) =>
        await dbContext.SubscriptionPayments.AddAsync(payment, cancellationToken);
}
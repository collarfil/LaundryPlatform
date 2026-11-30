using Laundry.Domain.Common;

namespace Laundry.Application.Abstractions;

public interface ISubscriptionRepository
{
    Task<SubscriptionPlan?> GetActivePlanByCodeAsync(string code, CancellationToken cancellationToken = default);

    Task<SubscriptionPlan?> GetPlanByIdAsync(Guid planId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SubscriptionPlan>> GetAllPlansAsync(CancellationToken cancellationToken = default);

    Task AddPlanAsync(SubscriptionPlan plan, CancellationToken cancellationToken = default);

    Task<bool> IsReferenceProcessedAsync(string paymentReference, CancellationToken cancellationToken = default);

    Task RecordProcessedReferenceAsync(string paymentReference, string provider, DateTimeOffset processedAtUtc, CancellationToken cancellationToken = default);
}
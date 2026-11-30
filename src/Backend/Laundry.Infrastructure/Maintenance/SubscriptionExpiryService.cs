using Laundry.Domain.Common;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Laundry.Infrastructure.Maintenance;

/// <summary>
/// Hourly job that marks subscriptions whose paid year has ended as Expired (and the business as SubscriptionExpired).
/// Access is already blocked the moment the period ends; this keeps statuses and reports accurate.
/// </summary>
public sealed class SubscriptionExpiryService(IServiceScopeFactory scopes, ILogger<SubscriptionExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                var expired = await RunOnceAsync(stoppingToken);
                if (expired > 0)
                    logger.LogInformation("Marked {Count} subscription(s) as expired.", expired);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Subscription expiry check failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LaundryDbContext>();
        var now = DateTimeOffset.UtcNow;

        var due = await db.TenantSubscriptions
            .Where(s => s.Status == SubscriptionStatus.Active && !s.IsLifetimeFree && s.CurrentPeriodEndUtc != null && s.CurrentPeriodEndUtc <= now)
            .ToListAsync(ct);
        if (due.Count == 0) return 0;

        var tenantIds = due.Select(s => s.TenantId).ToList();
        var businesses = await db.Businesses.Where(b => tenantIds.Contains(b.Id)).ToListAsync(ct);
        foreach (var sub in due) sub.MarkExpired(now);
        foreach (var business in businesses) business.MarkSubscriptionExpired(now);

        await db.SaveChangesAsync(ct);
        return due.Count;
    }
}

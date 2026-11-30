using Laundry.Application.Abstractions;
using Laundry.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Laundry.Infrastructure.Persistence;

public static class DatabaseSeeder
{
    public const string DefaultPlanCode = "ANNUAL";

    public static async Task SeedAsync(
        LaundryDbContext dbContext,
        IPasswordHasher passwordHasher,
        IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        await dbContext.Database.MigrateAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        // The annual plan. The super admin changes the price from the app; no redeploy needed.
        if (!await dbContext.SubscriptionPlans.AnyAsync(cancellationToken))
        {
            var price = configuration.GetValue<decimal?>("Subscriptions:DefaultAnnualPrice") ?? 50_000m;
            dbContext.SubscriptionPlans.Add(new SubscriptionPlan(
                Guid.NewGuid(), DefaultPlanCode, "Annual Subscription", new Money(price, "NGN"), now));
        }

        // The platform owner (super admin) registers once from the app, using the server's setup key
        // (SuperAdmin:SetupKey). Nothing is created automatically.
        //
        // Emergency recovery (lost password or authenticator phone): set SuperAdmin:RecoveryPassword on the server and
        // restart once. The owner's password is reset, two-step verification is turned off and owner-area blocks are lifted.
        // Remove the setting again straight after.
        var recoveryPassword = configuration["SuperAdmin:RecoveryPassword"];
        if (!string.IsNullOrWhiteSpace(recoveryPassword))
        {
            var owner = await dbContext.Users.FirstOrDefaultAsync(u => u.Role == UserRole.SuperAdmin, cancellationToken);
            if (owner is not null)
            {
                owner.ChangePasswordHash(passwordHasher.Hash(recoveryPassword));
                owner.DisableTotp();
                owner.SetActive(true);
                foreach (var block in await dbContext.BlockedClients.Where(b => b.LiftedAtUtc == null).ToListAsync(cancellationToken))
                    block.Lift(now);
                dbContext.AuditEvents.Add(new AuditEvent(null, owner.Id, owner.FullName, "admin.recovery",
                    "Owner password reset and two-step verification turned off via server recovery setting", null, now));
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

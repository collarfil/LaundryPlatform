using Laundry.Api.Contracts;
using Laundry.Api.Security;
using Laundry.Domain.Common;
using Laundry.Domain.Tenancy;
using Laundry.Infrastructure.Maintenance;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

/// <summary>Platform owner (super admin) features.</summary>
public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/admin").WithTags("SuperAdmin").RequireAuthorization(Policies.SuperAdmin);

        group.MapGet("/overview", async (LaundryDbContext db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var businesses = await LoadBusinessSummariesAsync(db, now, ct);
            var plans = await db.SubscriptionPlans.AsNoTracking().OrderBy(p => p.Code).ToListAsync(ct);
            var verified = await db.SubscriptionPayments.AsNoTracking().Where(p => p.IsVerifiedAndPaid).ToListAsync(ct);
            var recent = await db.SubscriptionPayments.AsNoTracking().OrderByDescending(p => p.CreatedAtUtc).Take(20).ToListAsync(ct);
            var names = businesses.ToDictionary(b => b.Id, b => b.Name);

            return Results.Ok(new AdminOverviewDto(
                TotalBusinesses: businesses.Count,
                ActiveBusinesses: businesses.Count(b => b.Status == BusinessStatus.Active && b.HasActiveAccess),
                PendingBusinesses: businesses.Count(b => b.Status == BusinessStatus.PendingSubscription),
                SuspendedBusinesses: businesses.Count(b => b.Status == BusinessStatus.Suspended),
                ExpiringWithin30Days: businesses.Count(b => b.HasActiveAccess && b.SubscriptionEndsUtc is { } end && end <= now.AddDays(30)),
                TotalRevenueCollected: verified.Sum(p => p.VerifiedAmount?.Amount ?? p.ExpectedAmount.Amount),
                VerifiedPaymentsCount: verified.Count,
                Currency: plans.FirstOrDefault()?.YearlyPrice.Currency ?? "NGN",
                Plans: plans.Select(p => p.ToDto()).ToList(),
                Businesses: businesses,
                RecentPayments: recent.Select(p => p.ToDto(names.GetValueOrDefault(p.TenantId))).ToList()));
        });

        group.MapGet("/businesses", async (LaundryDbContext db, CancellationToken ct) =>
            Results.Ok(await LoadBusinessSummariesAsync(db, DateTimeOffset.UtcNow, ct)));

        group.MapPost("/businesses/{id:guid}/suspend", async (Guid id, SuspendBusinessRequest request, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (business is null) return Results.NotFound(new { message = "Business not found." });
            business.Suspend(request.Reason, DateTimeOffset.UtcNow);
            AuditLog.Add(db, http, "admin.business.suspended", $"{business.Name}: {request.Reason}", tenantId: null);
            await db.SaveChangesAsync(ct);
            return Results.Ok(business.ToDto());
        });

        group.MapPost("/businesses/{id:guid}/reactivate", async (Guid id, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (business is null) return Results.NotFound(new { message = "Business not found." });
            var sub = await db.TenantSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == id, ct);
            business.Reactivate(sub?.HasActiveAccess(DateTimeOffset.UtcNow) == true, DateTimeOffset.UtcNow);
            AuditLog.Add(db, http, "admin.business.reactivated", business.Name);
            await db.SaveChangesAsync(ct);
            return Results.Ok(business.ToDto());
        });

        group.MapGet("/plans", async (LaundryDbContext db, CancellationToken ct) =>
            Results.Ok((await db.SubscriptionPlans.AsNoTracking().OrderBy(p => p.Code).ToListAsync(ct)).Select(p => p.ToDto())));

        // Change the annual price at runtime — no app update or redeploy required.
        group.MapPut("/plans/{code}", async (string code, UpdatePlanRequest request, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (request.YearlyPriceAmount is < 0m or > 100_000_000m)
                return Results.BadRequest(new { message = "Enter a yearly price between 0 and 100,000,000." });

            var normalizedCode = code.Trim().ToUpperInvariant();
            var plan = await db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Code == normalizedCode, ct);
            var now = DateTimeOffset.UtcNow;
            var currency = string.IsNullOrWhiteSpace(request.Currency)
                ? plan?.YearlyPrice.Currency ?? "NGN"
                : request.Currency.Trim().ToUpperInvariant();
            var price = new Money(request.YearlyPriceAmount, currency);

            if (plan is null)
            {
                plan = new SubscriptionPlan(Guid.NewGuid(), normalizedCode,
                    string.IsNullOrWhiteSpace(request.Name) ? $"{normalizedCode} Plan" : request.Name.Trim(),
                    price, now, request.DurationInYears ?? 1, request.IsActive ?? true);
                db.SubscriptionPlans.Add(plan);
            }
            else
            {
                plan.UpdateYearlyPrice(price, now);
                if (request.IsActive.HasValue)
                    plan.SetActive(request.IsActive.Value, now);
            }

            AuditLog.Add(db, http, "admin.plan.price", $"{plan.Code} set to {plan.YearlyPrice.Amount:N2} {plan.YearlyPrice.Currency}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(plan.ToDto());
        });

        group.MapGet("/subscription-payments", async (LaundryDbContext db, CancellationToken ct) =>
        {
            var names = await db.Businesses.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
            var payments = await db.SubscriptionPayments.AsNoTracking().OrderByDescending(p => p.CreatedAtUtc).Take(500).ToListAsync(ct);
            return Results.Ok(payments.Select(p => p.ToDto(names.GetValueOrDefault(p.TenantId))));
        });

        // ---- Complimentary (free, never-expiring) access, e.g. for the platform owner's own laundry ----
        group.MapPost("/businesses/{id:guid}/complimentary", async (Guid id, ComplimentaryAccessRequest request, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (business is null) return Results.NotFound(new { message = "Business not found." });
            var now = DateTimeOffset.UtcNow;
            var sub = await db.TenantSubscriptions.FirstOrDefaultAsync(s => s.TenantId == id, ct);
            if (sub is null)
            {
                sub = new TenantSubscription(Guid.NewGuid(), id, SubscriptionStatus.PendingPayment, now);
                db.TenantSubscriptions.Add(sub);
            }

            if (request.Enabled)
            {
                sub.GrantLifetimeFree(now);
                business.MarkSubscriptionActive(now);
            }
            else
            {
                sub.RevokeLifetimeFree(now);
                if (!sub.HasActiveAccess(now)) business.MarkSubscriptionExpired(now);
            }

            AuditLog.Add(db, http, request.Enabled ? "admin.free.granted" : "admin.free.removed", business.Name);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { business = business.ToDto(), complimentary = sub.IsLifetimeFree, status = sub.Status.ToString() });
        });

        // ---- Subscription promotions ----
        group.MapGet("/promo-codes", async (LaundryDbContext db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var codes = await db.PromoCodes.AsNoTracking().OrderByDescending(p => p.CreatedAtUtc).ToListAsync(ct);
            return Results.Ok(codes.Select(p => p.ToDto(now)));
        });

        group.MapPost("/promo-codes", async (UpsertPromoCodeRequest r, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var code = PromoCode.Normalize(r.Code);
            if (await db.PromoCodes.AnyAsync(p => p.Code == code, ct))
                return Results.Conflict(new { message = $"Promo code {code} already exists." });
            var now = DateTimeOffset.UtcNow;
            var promo = new PromoCode(Guid.NewGuid(), r.Code, r.Description ?? "", r.DiscountType, r.Value,
                r.ValidFromUtc, r.ValidUntilUtc, r.MaxRedemptions, now);
            promo.SetActive(r.IsActive);
            db.PromoCodes.Add(promo);
            AuditLog.Add(db, http, "admin.promo.created", $"{promo.Code}: {promo.Value} {promo.DiscountType}, max {promo.MaxRedemptions?.ToString() ?? "unlimited"}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(promo.ToDto(now));
        });

        group.MapPut("/promo-codes/{id:guid}", async (Guid id, UpsertPromoCodeRequest r, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var promo = await db.PromoCodes.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (promo is null) return Results.NotFound(new { message = "Promo code not found." });
            promo.Update(r.Code, r.Description ?? "", r.DiscountType, r.Value, r.ValidFromUtc, r.ValidUntilUtc, r.MaxRedemptions);
            promo.SetActive(r.IsActive);
            AuditLog.Add(db, http, "admin.promo.updated", $"{promo.Code}: {(promo.IsActive ? "on" : "off")}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(promo.ToDto(DateTimeOffset.UtcNow));
        });

        // ---- Database backups ----
        group.MapGet("/backups", (DatabaseBackupService backups) =>
            Results.Ok(new { directory = backups.BackupDirectory, files = backups.List() }));

        group.MapPost("/backups", async (DatabaseBackupService backups, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var file = await backups.RunAsync(ct);
            AuditLog.Add(db, http, "admin.backup", file.FileName);
            await db.SaveChangesAsync(ct);
            return Results.Ok(file);
        });

        // Platform-wide security log: admin sign-ins (incl. failures), price changes, free access, suspensions...
        group.MapGet("/audit", async (LaundryDbContext db, CancellationToken ct) =>
        {
            var events = await db.AuditEvents.AsNoTracking().OrderByDescending(a => a.AtUtc).Take(300).ToListAsync(ct);
            return Results.Ok(events.Select(a => new AuditEventDto(a.AtUtc, a.UserName, a.Action, a.Details, a.IpAddress, a.TenantId, a.DeviceId)));
        });

        // Devices / IPs barred from the owner area (e.g. tried to register a second platform owner).
        group.MapGet("/blocked", async (LaundryDbContext db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var blocks = await db.BlockedClients.AsNoTracking().Where(b => b.LiftedAtUtc == null)
                .OrderByDescending(b => b.BlockedAtUtc).Take(200).ToListAsync(ct);
            return Results.Ok(blocks.Where(b => b.IsActive(now))
                .Select(b => new BlockedClientDto(b.Id, b.DeviceId, b.IpAddress, b.Reason, b.BlockedAtUtc, b.BlockedUntilUtc)));
        });

        group.MapPost("/blocked/{id:guid}/lift", async (Guid id, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var block = await db.BlockedClients.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (block is null) return Results.NotFound(new { message = "Not found." });
            block.Lift(DateTimeOffset.UtcNow);
            AuditLog.Add(db, http, "admin.unblocked", $"Lifted bar on device {block.DeviceId ?? "-"} / IP {block.IpAddress ?? "-"}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { lifted = true });
        });

        // Run the subscription-expiry check now (it also runs automatically every hour).
        group.MapPost("/subscriptions/expire-check", async (SubscriptionExpiryService expiry, CancellationToken ct) =>
            Results.Ok(new { expired = await expiry.RunOnceAsync(ct) }));

        return app;
    }

    private static async Task<List<BusinessSummaryDto>> LoadBusinessSummariesAsync(LaundryDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var businesses = await db.Businesses.AsNoTracking().OrderByDescending(b => b.CreatedAtUtc).ToListAsync(ct);
        var subs = await db.TenantSubscriptions.AsNoTracking().ToDictionaryAsync(s => s.TenantId, ct);
        var staff = await db.Users.AsNoTracking().Where(u => u.TenantId != null)
            .GroupBy(u => u.TenantId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var invoices = await db.Invoices.AsNoTracking()
            .GroupBy(i => i.TenantId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        return businesses.Select(b =>
        {
            subs.TryGetValue(b.Id, out var sub);
            return new BusinessSummaryDto(
                b.Id, b.Name, b.OwnerName, b.Email, b.PhoneNumber, b.Status, b.SuspensionReason, b.CreatedAtUtc,
                sub is null ? null : sub.ToDto(null, now).Status,
                sub?.HasActiveAccess(now) == true,
                sub?.CurrentPeriodEndUtc,
                staff.GetValueOrDefault(b.Id),
                invoices.GetValueOrDefault(b.Id),
                sub?.IsLifetimeFree == true);
        }).ToList();
    }
}

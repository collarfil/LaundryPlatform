using System.Text.Json;
using Laundry.Api.Contracts;
using Laundry.Api.Security;
using Laundry.Application.Abstractions;
using Laundry.Application.Subscriptions;
using Laundry.Domain.Common;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

public static class SubscriptionEndpoints
{
    public static IEndpointRouteBuilder MapSubscriptionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/subscriptions").WithTags("Subscriptions");

        // Public: lets the registration screen show the current price set by the super admin.
        group.MapGet("/plans", async (LaundryDbContext db, CancellationToken ct) =>
        {
            var plans = await db.SubscriptionPlans.AsNoTracking().Where(p => p.IsActive)
                .OrderBy(p => p.DurationInYears).ToListAsync(ct);
            return Results.Ok(plans.Select(p => p.ToDto()));
        }).AllowAnonymous();

        // Preview the price with an optional promo code before paying.
        group.MapPost("/quote", async (QuoteRequest request, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var plan = await db.SubscriptionPlans.AsNoTracking()
                .FirstOrDefaultAsync(p => p.IsActive && p.Code == (request.PlanCode ?? "").Trim().ToUpper(), ct);
            if (plan is null) return Results.BadRequest(new { message = "Subscription plan not available." });
            var (quote, _) = await PriceAsync(db, plan, request.PromoCode, currentUser.TenantId, ct);
            return Results.Ok(quote);
        }).RequireAuthorization(Policies.Staff).RequireRateLimiting(RateLimits.Quote);

        group.MapGet("/me", async (LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var subscription = await db.TenantSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
            if (subscription is null)
                return Results.NotFound(new { message = "No subscription found for this business." });

            SubscriptionPlan? plan = subscription.SubscriptionPlanId is { } planId
                ? await db.SubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId, ct)
                : null;
            var payments = await db.SubscriptionPayments.AsNoTracking().Where(p => p.TenantId == tenantId)
                .OrderByDescending(p => p.CreatedAtUtc).Take(20).ToListAsync(ct);

            return Results.Ok(new
            {
                subscription = subscription.ToDto(plan, DateTimeOffset.UtcNow),
                payments = payments.Select(p => p.ToDto())
            });
        }).RequireAuthorization(Policies.Staff);

        // Step 4: owner picks the plan; we initialise payment with the provider and return its checkout URL.
        // Nothing is activated here.
        group.MapPost("/checkout", async (
            CheckoutRequest request,
            SubscriptionUseCases useCases,
            ISubscriptionRepository plansRepo,
            LaundryDbContext db,
            CurrentUser currentUser,
            IConfiguration configuration,
            CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var business = await db.Businesses.FirstAsync(b => b.Id == tenantId, ct);
            var subscription = await db.TenantSubscriptions.FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
            if (subscription is null)
            {
                subscription = new TenantSubscription(Guid.NewGuid(), tenantId, SubscriptionStatus.PendingPayment, DateTimeOffset.UtcNow);
                db.TenantSubscriptions.Add(subscription);
            }

            var plan = await plansRepo.GetActivePlanByCodeAsync(request.PlanCode ?? string.Empty, ct);
            if (plan is null)
                return Results.BadRequest(new { message = $"Subscription plan '{request.PlanCode}' is not available." });

            var (quote, promo) = await PriceAsync(db, plan, request.PromoCode, tenantId, ct);
            if (!string.IsNullOrWhiteSpace(request.PromoCode) && quote.PromoError is not null)
                return Results.BadRequest(new { message = quote.PromoError });
            var charge = new Money(quote.FinalPrice, plan.YearlyPrice.Currency);

            var now = DateTimeOffset.UtcNow;
            var provider = string.IsNullOrWhiteSpace(request.Provider) ? "PAYSTACK" : request.Provider.Trim().ToUpperInvariant();
            var result = await useCases.StartCheckoutAsync(new StartSubscriptionCheckoutCommand(
                TenantId: tenantId,
                PlanCode: plan.Code,
                Provider: provider,
                CustomerEmail: business.Email,
                CustomerPhone: business.PhoneNumber,
                CustomerName: business.Name,
                CallbackUrl: configuration["Subscriptions:PaymentCallbackUrl"] ?? "https://example.com/payment-complete",
                RequestedAtUtc: now,
                ChargeAmount: charge), subscription, ct);

            if (result.IsLifetimeFree)
                return Results.Ok(result);

            if (string.IsNullOrWhiteSpace(result.AuthorizationUrl) || string.IsNullOrWhiteSpace(result.PaymentReference))
                return Results.Json(new { message = $"Could not start payment with {provider}. Check the payment gateway keys and try again." }, statusCode: 502);

            db.SubscriptionPayments.Add(new SubscriptionPayment(
                Guid.NewGuid(), tenantId, plan.Id, provider, result.PaymentReference,
                charge, now, promo?.Code, quote.Discount));
            await db.SaveChangesAsync(ct);
            return Results.Ok(result);
        }).RequireAuthorization(Policies.BusinessAdmin);

        // Step 5-6: after paying in the browser, the app asks the backend to confirm with the provider.
        // Activation only happens when the provider confirms the full amount was paid.
        group.MapPost("/verify", async (
            VerifyPaymentRequest request,
            SubscriptionUseCases useCases,
            LaundryDbContext db,
            CurrentUser currentUser,
            CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var reference = request.PaymentReference?.Trim() ?? string.Empty;
            var payment = await db.SubscriptionPayments.FirstOrDefaultAsync(
                p => p.PaymentReference == reference && p.TenantId == tenantId, ct);
            if (payment is null)
                return Results.NotFound(new { message = $"Payment reference '{reference}' was not found for your business." });

            var result = await VerifyAndActivateAsync(useCases, db, payment, payment.Provider, ct);
            return result.Succeeded ? Results.Ok(result) : Results.UnprocessableEntity(result);
        }).RequireAuthorization(Policies.BusinessAdmin);

        // Provider-to-server notification (works even if the user closes the app before verifying).
        group.MapPost("/webhooks/{provider}", async (
            string provider,
            HttpRequest httpRequest,
            IEnumerable<IPaymentGateway> gateways,
            SubscriptionUseCases useCases,
            LaundryDbContext db,
            CancellationToken ct) =>
        {
            var normalizedProvider = provider.Trim().ToUpperInvariant();
            var gateway = gateways.FirstOrDefault(g => string.Equals(g.ProviderName, normalizedProvider, StringComparison.OrdinalIgnoreCase));
            if (gateway is null)
                return Results.BadRequest(new { message = $"Unsupported webhook provider '{provider}'." });

            using var reader = new StreamReader(httpRequest.Body);
            var rawBody = await reader.ReadToEndAsync(ct);
            var signature = normalizedProvider switch
            {
                "PAYSTACK" => httpRequest.Headers["x-paystack-signature"].FirstOrDefault() ?? string.Empty,
                "FLUTTERWAVE" => httpRequest.Headers["verif-hash"].FirstOrDefault() ?? string.Empty,
                _ => string.Empty
            };
            if (!gateway.IsWebhookSignatureValid(rawBody, signature))
                return Results.Unauthorized();

            var reference = ExtractPaymentReference(rawBody, normalizedProvider);
            if (string.IsNullOrWhiteSpace(reference))
                return Results.BadRequest(new { message = "Webhook payload missing payment reference." });

            var payment = await db.SubscriptionPayments.FirstOrDefaultAsync(x => x.PaymentReference == reference, ct);
            if (payment is null)
                return Results.Ok(new { status = "ignored", reason = "Unknown payment reference" });

            // Never trust the webhook body: re-verify with the provider's API.
            var result = await VerifyAndActivateAsync(useCases, db, payment, normalizedProvider, ct);
            return Results.Ok(new { status = result.Succeeded ? "activated" : "not-activated", result.FailureReason });
        }).AllowAnonymous();

        return app;
    }

    private static async Task<VerifySubscriptionPaymentResult> VerifyAndActivateAsync(
        SubscriptionUseCases useCases,
        LaundryDbContext db,
        SubscriptionPayment payment,
        string provider,
        CancellationToken ct)
    {
        var subscription = await db.TenantSubscriptions.FirstOrDefaultAsync(s => s.TenantId == payment.TenantId, ct)
                           ?? throw new InvalidOperationException("Subscription record not found for this business.");

        var result = await useCases.VerifyAndActivateAsync(
            new VerifySubscriptionPaymentCommand(provider, payment.PaymentReference, DateTimeOffset.UtcNow),
            subscription, payment, ct);

        if (result.Succeeded)
        {
            var business = await db.Businesses.FirstOrDefaultAsync(b => b.Id == payment.TenantId, ct);
            business?.MarkSubscriptionActive(DateTimeOffset.UtcNow);
            if (payment.PromoCode is { } code)
            {
                var promo = await db.PromoCodes.FirstOrDefaultAsync(p => p.Code == code, ct);
                promo?.SyncRedemptionCount(await db.SubscriptionPayments.CountAsync(p => p.PromoCode == code && p.IsVerifiedAndPaid, ct));
            }
            await db.SaveChangesAsync(ct);
        }

        return result;
    }

    /// <summary>Server-side price: plan price less any valid promo discount. The app never decides the amount.</summary>
    private static async Task<(QuoteDto Quote, PromoCode? Promo)> PriceAsync(LaundryDbContext db, SubscriptionPlan plan, string? promoCode, Guid? tenantId, CancellationToken ct)
    {
        var price = plan.YearlyPrice.Amount;
        PromoCode? promo = null;
        string? error = null;

        if (!string.IsNullOrWhiteSpace(promoCode))
        {
            var code = PromoCode.Normalize(promoCode);
            promo = await db.PromoCodes.FirstOrDefaultAsync(p => p.Code == code, ct);
            error = promo is null ? "Promo code not recognised." : promo.WhyNotUsable(DateTimeOffset.UtcNow);

            if (promo is not null && error is null)
            {
                // One use per business.
                if (tenantId is { } tid && await db.SubscriptionPayments.AnyAsync(p => p.TenantId == tid && p.PromoCode == code && p.IsVerifiedAndPaid, ct))
                    error = "Your business has already used this promo code.";

                // Usage limit counts real verified payments plus checkouts in progress (reserved for 2 hours),
                // so many owners paying at the same moment cannot exceed the limit.
                if (error is null && promo.MaxRedemptions is { } max)
                {
                    var since = DateTimeOffset.UtcNow.AddHours(-2);
                    var used = await db.SubscriptionPayments.CountAsync(p => p.PromoCode == code && p.IsVerifiedAndPaid, ct);
                    var reserved = await db.SubscriptionPayments
                        .Where(p => p.PromoCode == code && !p.IsVerifiedAndPaid && p.FailureReason == null && p.CreatedAtUtc > since
                                    && (tenantId == null || p.TenantId != tenantId))
                        .Select(p => p.TenantId).Distinct().CountAsync(ct);
                    if (used + reserved >= max)
                        error = "This promo code has been fully used.";
                }
            }
            if (error is not null) promo = null;
        }

        var discount = promo?.DiscountOn(price) ?? 0m;
        return (new QuoteDto(plan.Code, plan.Name, price, discount, price - discount, plan.YearlyPrice.Currency,
            promo?.Code, promo?.Description, error), promo);
    }

    private static string? ExtractPaymentReference(string rawBody, string provider)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;
            if (root.TryGetProperty("data", out var data))
            {
                if (provider == "PAYSTACK" && data.TryGetProperty("reference", out var paystackRef))
                    return paystackRef.GetString();
                if (provider == "FLUTTERWAVE" && data.TryGetProperty("tx_ref", out var fwRef))
                    return fwRef.GetString();
            }
            return root.TryGetProperty("tx_ref", out var rootTxRef) ? rootTxRef.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

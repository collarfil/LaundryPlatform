using Laundry.Domain.Tenancy;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Security;

/// <summary>
/// Server-side gate for every business feature: the user must still be active, the business must not be
/// suspended, and its subscription must be active and unexpired. The mobile app cannot bypass this.
/// </summary>
public sealed class ActiveSubscriptionFilter(LaundryDbContext db, CurrentUser currentUser) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var tenantId = currentUser.TenantId;
        if (tenantId is null)
            return Results.Json(new { code = "NO_BUSINESS", message = "This action requires a business account." }, statusCode: 403);

        var ct = context.HttpContext.RequestAborted;
        var userActive = await db.Users.AsNoTracking()
            .Where(u => u.Id == currentUser.UserId)
            .Select(u => (bool?)u.IsActive)
            .FirstOrDefaultAsync(ct);
        if (userActive != true)
            return Results.Json(new { code = "USER_DISABLED", message = "Your account has been deactivated. Contact your manager." }, statusCode: 403);

        var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == tenantId, ct);
        if (business is null)
            return Results.Json(new { code = "NO_BUSINESS", message = "Business not found." }, statusCode: 403);
        if (business.Status == BusinessStatus.Suspended)
            return Results.Json(new { code = "TENANT_SUSPENDED", message = $"This business has been suspended. {business.SuspensionReason}".Trim() }, statusCode: 403);

        var subscription = await db.TenantSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (subscription is null || !subscription.HasActiveAccess(DateTimeOffset.UtcNow))
            return Results.Json(new { code = "SUBSCRIPTION_INACTIVE", message = "Your annual subscription is not active. Please renew to continue." }, statusCode: StatusCodes.Status402PaymentRequired);

        return await next(context);
    }
}

public static class EndpointSecurityExtensions
{
    /// <summary>Signed-in business user with an active, paid subscription.</summary>
    public static TBuilder RequireActiveBusiness<TBuilder>(this TBuilder builder, string policy = Policies.Staff)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.RequireAuthorization(policy);
        builder.AddEndpointFilter<TBuilder, ActiveSubscriptionFilter>();
        return builder;
    }
}

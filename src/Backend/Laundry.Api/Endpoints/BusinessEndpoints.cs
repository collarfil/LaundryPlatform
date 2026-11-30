using Laundry.Api.Contracts;
using Laundry.Api.Security;
using Laundry.Application.Abstractions;
using Laundry.Domain.Common;
using Laundry.Domain.Security;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

/// <summary>Laundry business admin: profile, VAT/invoice settings and staff accounts.</summary>
public static class BusinessEndpoints
{
    public static IEndpointRouteBuilder MapBusinessEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/business").WithTags("Business");

        // Readable even before payment so the app can show the business name and status.
        group.MapGet("/profile", async (LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == tenantId, ct);
            return business is null ? Results.NotFound() : Results.Ok(business.ToDto());
        }).RequireAuthorization(Policies.Staff);

        group.MapPut("/profile", async (UpdateBusinessRequest request, LaundryDbContext db, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var business = await db.Businesses.FirstAsync(b => b.Id == tenantId, ct);
            var now = DateTimeOffset.UtcNow;
            business.UpdateProfile(request.Name, request.OwnerName, request.PhoneNumber, request.Address, request.BranchName, now);
            business.ConfigureTax(request.VatEnabled, request.VatRatePercent, now);
            business.ConfigureInvoicePrefix(request.InvoicePrefix, now);
            if (request.MaxAttendantDiscountPercent is { } limit)
                business.ConfigureDiscountLimit(limit, now);
            AuditLog.Add(db, http, "business.settings", $"VAT {(business.VatEnabled ? business.VatRatePercent + "%" : "off")}, prefix {business.InvoicePrefix}, attendant discount cap {business.MaxAttendantDiscountPercent}%");
            await db.SaveChangesAsync(ct);
            return Results.Ok(business.ToDto());
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapGet("/staff", async (LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var users = await db.Users.AsNoTracking().Where(u => u.TenantId == tenantId).OrderBy(u => u.FullName).ToListAsync(ct);
            return Results.Ok(users.Select(u => u.ToDto()));
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapPost("/staff", async (CreateStaffRequest request, LaundryDbContext db, IPasswordHasher hasher, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            if (request.Role == UserRole.SuperAdmin)
                return Results.BadRequest(new { message = "Role must be Attendant or BusinessAdmin." });
            if (string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
                return Results.BadRequest(new { message = "Enter a valid email address for the staff login." });
            if (PasswordPolicy.Validate(request.Password, request.Email) is { } weak)
                return Results.BadRequest(new { message = weak });

            var username = AppUser.NormalizeUsername(request.Email);
            if (await db.Users.AnyAsync(u => u.Username == username, ct))
                return Results.Conflict(new { message = "A user with this email already exists." });

            var user = new AppUser(Guid.NewGuid(), tenantId, request.FullName, request.Email, hasher.Hash(request.Password),
                request.Role, DateTimeOffset.UtcNow, request.PhoneNumber);
            db.Users.Add(user);
            AuditLog.Add(db, http, "staff.created", $"{user.FullName} ({user.Username}) as {user.Role}");
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/business/staff/{user.Id}", user.ToDto());
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapPut("/staff/{id:guid}", async (Guid id, UpdateStaffRequest request, LaundryDbContext db, IPasswordHasher hasher, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.TenantId == tenantId, ct);
            if (user is null) return Results.NotFound(new { message = "Staff member not found." });
            if (user.Id == currentUser.UserId && (!request.IsActive || request.Role != UserRole.BusinessAdmin))
                return Results.BadRequest(new { message = "You cannot deactivate or demote your own account." });

            // The business owner's account can only be changed by the owner (protects against a rogue manager).
            var ownerEmail = await db.Businesses.Where(b => b.Id == tenantId).Select(b => b.Email).FirstAsync(ct);
            if (user.Username == ownerEmail && user.Id != currentUser.UserId)
                return Results.Json(new { message = "Only the business owner can change the owner's account." }, statusCode: 403);

            var before = $"{user.Role}/{(user.IsActive ? "active" : "inactive")}";

            user.UpdateProfile(request.FullName, request.PhoneNumber);
            user.ChangeRole(request.Role);
            user.SetActive(request.IsActive);
            if (!string.IsNullOrEmpty(request.NewPassword))
            {
                if (PasswordPolicy.Validate(request.NewPassword, user.Username) is { } weak)
                    return Results.BadRequest(new { message = weak });
                user.ChangePasswordHash(hasher.Hash(request.NewPassword));
            }

            AuditLog.Add(db, http, "staff.updated",
                $"{user.FullName}: {before} -> {user.Role}/{(user.IsActive ? "active" : "inactive")}{(string.IsNullOrEmpty(request.NewPassword) ? "" : ", password reset")}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(user.ToDto());
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        // Security log for this business (staff changes, price changes, cancellations, discounts...).
        group.MapGet("/audit", async (LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var events = await db.AuditEvents.AsNoTracking().Where(a => a.TenantId == tenantId)
                .OrderByDescending(a => a.AtUtc).Take(200).ToListAsync(ct);
            return Results.Ok(events.Select(a => new AuditEventDto(a.AtUtc, a.UserName, a.Action, a.Details, a.IpAddress, a.TenantId)));
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        return app;
    }
}

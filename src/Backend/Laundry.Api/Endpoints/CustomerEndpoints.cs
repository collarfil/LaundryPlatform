using Laundry.Api.Contracts;
using Laundry.Api.Security;
using Laundry.Domain.Customers;
using Laundry.Domain.Invoices;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

public static class CustomerEndpoints
{
    public static IEndpointRouteBuilder MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/customers").WithTags("Customers").RequireActiveBusiness();

        // Search by name or phone number (spaces/dashes in phone numbers are ignored).
        group.MapGet("/", async (string? q, LaundryDbContext db, CancellationToken ct) =>
        {
            var query = db.Customers.AsNoTracking();
            var text = q?.Trim() ?? string.Empty;
            if (text.Length > 0)
            {
                var pattern = $"%{text}%";
                var digits = Customer.NormalizePhone(text).TrimStart('+');
                var phonePattern = digits.Length >= 3 ? $"%{digits}%" : null;
                query = query.Where(c => EF.Functions.ILike(c.FullName, pattern)
                                         || (phonePattern != null && EF.Functions.Like(c.PhoneNumber, phonePattern)));
            }

            var customers = await query.OrderBy(c => c.FullName).Take(50).ToListAsync(ct);
            return Results.Ok(customers.Select(c => c.ToDto()));
        });

        // Customers who still owe money (uncancelled invoices with a balance), biggest debt first.
        group.MapGet("/debtors", async (LaundryDbContext db, CancellationToken ct) =>
        {
            var rows = await db.Invoices.AsNoTracking()
                .Where(i => i.BalanceDue > 0 && i.Status != OrderStatus.Cancelled)
                .GroupBy(i => i.CustomerId)
                .Select(g => new
                {
                    CustomerId = g.Key,
                    Outstanding = g.Sum(i => i.BalanceDue),
                    Count = g.Count(),
                    Oldest = g.Min(i => i.CreatedAtUtc)
                })
                .OrderByDescending(r => r.Outstanding)
                .Take(200)
                .ToListAsync(ct);

            var ids = rows.Select(r => r.CustomerId).ToList();
            var customers = await db.Customers.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
            return Results.Ok(rows.Where(r => customers.ContainsKey(r.CustomerId)).Select(r =>
            {
                var c = customers[r.CustomerId];
                return new DebtorDto(c.Id, c.FullName, c.PhoneNumber, r.Outstanding, r.Count, r.Oldest);
            }));
        });

        group.MapGet("/{id:guid}", async (Guid id, LaundryDbContext db, CancellationToken ct) =>
        {
            var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
            return customer is null ? Results.NotFound(new { message = "Customer not found." }) : Results.Ok(customer.ToDto());
        });

        group.MapPost("/", async (UpsertCustomerRequest request, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var phone = Customer.NormalizePhone(request.PhoneNumber);
            var existing = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.PhoneNumber == phone, ct);
            if (existing is not null)
                return Results.Conflict(new { message = $"{existing.FullName} is already registered with this phone number.", customer = existing.ToDto() });

            var customer = new Customer(Guid.NewGuid(), tenantId, request.FullName, request.PhoneNumber, DateTimeOffset.UtcNow,
                request.Email, request.Address, request.Notes);
            db.Customers.Add(customer);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/customers/{customer.Id}", customer.ToDto());
        });

        group.MapPut("/{id:guid}", async (Guid id, UpsertCustomerRequest request, LaundryDbContext db, CancellationToken ct) =>
        {
            var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (customer is null) return Results.NotFound(new { message = "Customer not found." });

            var phone = Customer.NormalizePhone(request.PhoneNumber);
            if (await db.Customers.AnyAsync(c => c.Id != id && c.PhoneNumber == phone, ct))
                return Results.Conflict(new { message = "Another customer already uses this phone number." });

            customer.Update(request.FullName, request.PhoneNumber, request.Email, request.Address, request.Notes);
            await db.SaveChangesAsync(ct);
            return Results.Ok(customer.ToDto());
        });

        // Customer transaction history.
        group.MapGet("/{id:guid}/invoices", async (Guid id, LaundryDbContext db, CancellationToken ct) =>
        {
            var invoices = await db.Invoices.AsNoTracking().Include(i => i.Lines)
                .Where(i => i.CustomerId == id).OrderByDescending(i => i.CreatedAtUtc).ToListAsync(ct);
            return Results.Ok(invoices.Select(i => i.ToSummaryDto()));
        });

        return app;
    }
}

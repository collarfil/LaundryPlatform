using Laundry.Api.Contracts;
using Laundry.Api.Reports;
using Laundry.Api.Security;
using Laundry.Domain.Expenses;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

/// <summary>Business expenses (admin only). Used by the expenses and profit &amp; loss reports.</summary>
public static class ExpenseEndpoints
{
    public static IEndpointRouteBuilder MapExpenseEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/expenses").WithTags("Expenses").RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapGet("/categories", () => Results.Ok(Expense.SuggestedCategories));

        group.MapGet("/", async (DateOnly? from, DateOnly? to, string? category, LaundryDbContext db, CancellationToken ct) =>
        {
            var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from ?? ReportPeriod.Today.AddDays(-30), to ?? ReportPeriod.Today);
            var query = db.Expenses.AsNoTracking().Where(e => e.SpentAtUtc >= fromUtc && e.SpentAtUtc < toUtc);
            if (!string.IsNullOrWhiteSpace(category)) query = query.Where(e => e.Category == category);
            var items = await query.OrderByDescending(e => e.SpentAtUtc).ToListAsync(ct);
            return Results.Ok(items.Select(ToDto));
        });

        group.MapPost("/", async (UpsertExpenseRequest r, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            if (r.Amount > 1_000_000_000m) return Results.BadRequest(new { message = "Amount is too large." });
            var expense = new Expense(Guid.NewGuid(), currentUser.RequireTenantId(), r.SpentAtUtc ?? now, r.Category, r.Description,
                r.Amount, r.Method, r.Reference, currentUser.ToActor(), now);
            db.Expenses.Add(expense);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/expenses/{expense.Id}", ToDto(expense));
        });

        group.MapPut("/{id:guid}", async (Guid id, UpsertExpenseRequest r, LaundryDbContext db, CancellationToken ct) =>
        {
            var expense = await db.Expenses.FirstOrDefaultAsync(e => e.Id == id, ct);
            if (expense is null) return Results.NotFound(new { message = "Expense not found." });
            expense.Update(r.SpentAtUtc ?? expense.SpentAtUtc, r.Category, r.Description, r.Amount, r.Method, r.Reference);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(expense));
        });

        group.MapDelete("/{id:guid}", async (Guid id, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var expense = await db.Expenses.FirstOrDefaultAsync(e => e.Id == id, ct);
            if (expense is null) return Results.NotFound(new { message = "Expense not found." });
            AuditLog.Add(db, http, "expense.deleted", $"{expense.Category}: {expense.Description} {expense.Amount:N2}");
            db.Expenses.Remove(expense);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }

    private static ExpenseDto ToDto(Expense e) =>
        new(e.Id, e.SpentAtUtc, e.Category, e.Description, e.Amount, e.Method, e.Reference, e.RecordedByName);
}

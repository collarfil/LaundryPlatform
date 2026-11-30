using Laundry.Api.Contracts;
using Laundry.Api.Reports;
using Laundry.Api.Security;
using Laundry.Domain.Accounting;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

/// <summary>Accounting: income entries (description, amount, date). Business admin only.</summary>
public static class IncomeEndpoints
{
    public static IEndpointRouteBuilder MapIncomeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/income").WithTags("Accounting").RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapGet("/", async (DateOnly? from, DateOnly? to, LaundryDbContext db, CancellationToken ct) =>
        {
            var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from ?? ReportPeriod.Today.AddDays(-30), to ?? ReportPeriod.Today);
            var items = await db.Incomes.AsNoTracking().Where(i => i.ReceivedAtUtc >= fromUtc && i.ReceivedAtUtc < toUtc)
                .OrderBy(i => i.ReceivedAtUtc).ToListAsync(ct);
            return Results.Ok(items.Select(ToDto));
        });

        group.MapPost("/", async (UpsertIncomeRequest r, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var income = new Income(Guid.NewGuid(), currentUser.RequireTenantId(), r.ReceivedAtUtc ?? now, r.Description, r.Amount, currentUser.ToActor(), now);
            db.Incomes.Add(income);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/income/{income.Id}", ToDto(income));
        });

        group.MapPut("/{id:guid}", async (Guid id, UpsertIncomeRequest r, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var income = await db.Incomes.FirstOrDefaultAsync(i => i.Id == id, ct);
            if (income is null) return Results.NotFound(new { message = "Income entry not found." });
            AuditLog.Add(db, http, "income.updated", $"{income.Description} {income.Amount:N2} -> {r.Description} {r.Amount:N2}");
            income.Update(r.ReceivedAtUtc ?? income.ReceivedAtUtc, r.Description, r.Amount);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(income));
        });

        group.MapDelete("/{id:guid}", async (Guid id, LaundryDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var income = await db.Incomes.FirstOrDefaultAsync(i => i.Id == id, ct);
            if (income is null) return Results.NotFound(new { message = "Income entry not found." });
            AuditLog.Add(db, http, "income.deleted", $"{income.Description}: {income.Amount:N2}");
            db.Incomes.Remove(income);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        return app;
    }

    private static IncomeDto ToDto(Income i) => new(i.Id, i.ReceivedAtUtc, i.Description, i.Amount, i.RecordedByName);
}

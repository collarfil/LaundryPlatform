using Laundry.Api.Contracts;
using Laundry.Api.Security;
using Laundry.Domain.Catalog;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

/// <summary>Garments, service types and the garment × service price list.</summary>
public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/catalog").WithTags("Catalog");

        group.MapGet("/", async (bool? includeInactive, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var all = includeInactive == true && currentUser.IsBusinessAdmin;
            var business = await db.Businesses.AsNoTracking().FirstAsync(b => b.Id == tenantId, ct);

            var garments = await db.GarmentItems.AsNoTracking().Where(g => all || g.IsActive)
                .OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToListAsync(ct);
            var services = await db.ServiceTypes.AsNoTracking().Where(s => all || s.IsActive)
                .OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(ct);
            var gNames = garments.ToDictionary(g => g.Id, g => g.Name);
            var sNames = services.ToDictionary(s => s.Id, s => s.Name);
            var prices = await db.PriceListItems.AsNoTracking().Where(p => all || p.IsActive).ToListAsync(ct);

            var priceDtos = prices
                .Where(p => gNames.ContainsKey(p.GarmentItemId) && sNames.ContainsKey(p.ServiceTypeId))
                .Select(p => new PriceDto(p.Id, p.GarmentItemId, gNames[p.GarmentItemId], p.ServiceTypeId, sNames[p.ServiceTypeId], p.UnitPrice, p.IsActive))
                .OrderBy(p => p.GarmentName).ThenBy(p => p.ServiceName)
                .ToList();

            return Results.Ok(new CatalogDto(
                garments.Select(g => g.ToDto()).ToList(),
                services.Select(s => s.ToDto()).ToList(),
                priceDtos,
                business.Currency,
                business.EffectiveVatRatePercent));
        }).RequireActiveBusiness();

        group.MapPost("/garments", async (UpsertNamedItemRequest request, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var name = request.Name?.Trim() ?? string.Empty;
            if (await db.GarmentItems.AnyAsync(g => g.Name == name, ct))
                return Results.Conflict(new { message = $"'{name}' already exists." });
            var order = await db.GarmentItems.CountAsync(ct);
            var item = new GarmentItem(Guid.NewGuid(), tenantId, name, order);
            item.SetActive(request.IsActive);
            db.GarmentItems.Add(item);
            await db.SaveChangesAsync(ct);
            return Results.Ok(item.ToDto());
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapPut("/garments/{id:guid}", async (Guid id, UpsertNamedItemRequest request, LaundryDbContext db, CancellationToken ct) =>
        {
            var item = await db.GarmentItems.FirstOrDefaultAsync(g => g.Id == id, ct);
            if (item is null) return Results.NotFound(new { message = "Item not found." });
            item.Rename(request.Name);
            item.SetActive(request.IsActive);
            await db.SaveChangesAsync(ct);
            return Results.Ok(item.ToDto());
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapPost("/services", async (UpsertNamedItemRequest request, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var name = request.Name?.Trim() ?? string.Empty;
            if (await db.ServiceTypes.AnyAsync(s => s.Name == name, ct))
                return Results.Conflict(new { message = $"'{name}' already exists." });
            var order = await db.ServiceTypes.CountAsync(ct);
            var service = new ServiceType(Guid.NewGuid(), tenantId, name, order);
            service.SetActive(request.IsActive);
            db.ServiceTypes.Add(service);
            await db.SaveChangesAsync(ct);
            return Results.Ok(service.ToDto());
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapPut("/services/{id:guid}", async (Guid id, UpsertNamedItemRequest request, LaundryDbContext db, CancellationToken ct) =>
        {
            var service = await db.ServiceTypes.FirstOrDefaultAsync(s => s.Id == id, ct);
            if (service is null) return Results.NotFound(new { message = "Service not found." });
            service.Rename(request.Name);
            service.SetActive(request.IsActive);
            await db.SaveChangesAsync(ct);
            return Results.Ok(service.ToDto());
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        // Create or update prices in bulk (garment × service).
        group.MapPut("/prices", async (IReadOnlyList<UpsertPriceRequest> requests, LaundryDbContext db, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            var now = DateTimeOffset.UtcNow;
            var garmentIds = (await db.GarmentItems.Select(g => g.Id).ToListAsync(ct)).ToHashSet();
            var serviceIds = (await db.ServiceTypes.Select(s => s.Id).ToListAsync(ct)).ToHashSet();
            var existing = await db.PriceListItems.ToListAsync(ct);
            if (requests.Count > 2000)
                return Results.BadRequest(new { message = "Too many prices in one request." });
            if (requests.Any(r => r.UnitPrice is < 0 or > 10_000_000m))
                return Results.BadRequest(new { message = "Prices must be between 0 and 10,000,000." });
            var changes = new List<string>();

            foreach (var r in requests)
            {
                if (!garmentIds.Contains(r.GarmentItemId) || !serviceIds.Contains(r.ServiceTypeId))
                    return Results.BadRequest(new { message = "Unknown garment or service in price list." });

                var price = existing.FirstOrDefault(p => p.GarmentItemId == r.GarmentItemId && p.ServiceTypeId == r.ServiceTypeId);
                if (price is null)
                {
                    price = new PriceListItem(Guid.NewGuid(), tenantId, r.GarmentItemId, r.ServiceTypeId, r.UnitPrice, now);
                    db.PriceListItems.Add(price);
                    existing.Add(price);
                }
                else
                {
                    if (price.UnitPrice != r.UnitPrice) changes.Add($"{price.UnitPrice:N0}->{r.UnitPrice:N0}");
                    price.ChangePrice(r.UnitPrice, now);
                }
                price.SetActive(r.IsActive, now);
            }

            AuditLog.Add(db, http, "prices.updated", $"{requests.Count} price(s) saved; changed: {string.Join(", ", changes.Take(20))}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { updated = requests.Count });
        }).RequireActiveBusiness(Policies.BusinessAdmin);

        return app;
    }
}

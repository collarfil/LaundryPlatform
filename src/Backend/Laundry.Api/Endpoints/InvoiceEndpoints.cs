using Laundry.Api.Contracts;
using Laundry.Api.Security;
using Laundry.Domain.Invoices;
using Laundry.Infrastructure.Documents;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

/// <summary>Multi-item invoices, payment history, order status tracking and printable documents.</summary>
public static class InvoiceEndpoints
{
    public static IEndpointRouteBuilder MapInvoiceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/invoices").WithTags("Invoices").RequireActiveBusiness();

        group.MapPost("/", async (CreateInvoiceRequest request, LaundryDbContext db, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var tenantId = currentUser.RequireTenantId();
            if (request.Lines is null || request.Lines.Count == 0)
                return Results.BadRequest(new { message = "Add at least one item to the invoice." });
            if (request.AmountPaid < 0m)
                return Results.BadRequest(new { message = "Amount paid cannot be negative." });

            var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct);
            if (customer is null)
                return Results.BadRequest(new { message = "Select or register a customer first." });

            // Prices always come from the business's price list — the app cannot set them.
            var garmentIds = request.Lines.Select(l => l.GarmentItemId).Distinct().ToList();
            var serviceIds = request.Lines.Select(l => l.ServiceTypeId).Distinct().ToList();
            var garments = await db.GarmentItems.AsNoTracking().Where(g => garmentIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, ct);
            var services = await db.ServiceTypes.AsNoTracking().Where(s => serviceIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
            var prices = await db.PriceListItems.AsNoTracking()
                .Where(p => p.IsActive && garmentIds.Contains(p.GarmentItemId) && serviceIds.Contains(p.ServiceTypeId))
                .ToListAsync(ct);

            var drafts = new List<InvoiceLineDraft>();
            foreach (var line in request.Lines)
            {
                if (!garments.TryGetValue(line.GarmentItemId, out var garment) || !garment.IsActive)
                    return Results.BadRequest(new { message = "One of the selected items is not available." });
                if (!services.TryGetValue(line.ServiceTypeId, out var service) || !service.IsActive)
                    return Results.BadRequest(new { message = "One of the selected services is not available." });
                var price = prices.FirstOrDefault(p => p.GarmentItemId == garment.Id && p.ServiceTypeId == service.Id);
                if (price is null)
                    return Results.BadRequest(new { message = $"No price is set for {garment.Name} – {service.Name}. Ask your admin to add it." });
                if (line.Quantity <= 0m)
                    return Results.BadRequest(new { message = $"Quantity for {garment.Name} must be greater than zero." });

                drafts.Add(new InvoiceLineDraft(garment.Id, garment.Name, service.Id, service.Name, line.Quantity, price.UnitPrice));
            }

            var now = DateTimeOffset.UtcNow;
            var actor = currentUser.ToActor();

            // The invoice number and the invoice are saved in one transaction.
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var business = await db.Businesses.AsNoTracking().FirstAsync(b => b.Id == tenantId, ct);
            var sequence = (await db.Database.SqlQuery<int>(
                    $"""UPDATE "Businesses" SET "LastInvoiceNumber" = "LastInvoiceNumber" + 1 WHERE "Id" = {tenantId} RETURNING "LastInvoiceNumber" AS "Value" """)
                .ToListAsync(ct)).Single();

            // Customer discount: by amount or percent, applied before VAT. Attendants are capped by the business setting.
            var subtotal = drafts.Sum(d => decimal.Round(d.Quantity * d.UnitPrice, 2, MidpointRounding.AwayFromZero));
            var discount = request.DiscountAmount is > 0 ? request.DiscountAmount.Value
                : request.DiscountPercent is > 0 ? decimal.Round(subtotal * request.DiscountPercent.Value / 100m, 2, MidpointRounding.AwayFromZero)
                : 0m;
            if (discount > subtotal)
                return Results.BadRequest(new { message = "Discount cannot be more than the subtotal." });
            if (discount > 0 && !currentUser.IsBusinessAdmin && subtotal > 0
                && discount / subtotal * 100m > business.MaxAttendantDiscountPercent + 0.001m)
                return Results.BadRequest(new { message = $"Attendants can give at most {business.MaxAttendantDiscountPercent:0.##}% discount. Ask your admin for a bigger discount." });

            var invoice = Invoice.Create(
                Guid.NewGuid(), tenantId, sequence, business.FormatInvoiceNumber(sequence),
                customer.Id, customer.FullName, customer.PhoneNumber, drafts,
                business.EffectiveVatRatePercent, actor, now, request.ExpectedReadyAtUtc, request.Notes,
                discount, request.DiscountReason);

            if (request.AmountPaid > 0m)
            {
                if (request.AmountPaid > invoice.GrandTotal)
                    return Results.BadRequest(new { message = $"Amount paid cannot be more than the grand total ({invoice.GrandTotal:N2})." });
                invoice.RecordPayment(request.AmountPaid, request.PaymentMethod, request.PaymentReference, actor, now);
            }

            db.Invoices.Add(invoice);
            if (invoice.DiscountAmount > 0)
                AuditLog.Add(db, http, "invoice.discount", $"{invoice.InvoiceNumber}: discount {invoice.DiscountAmount:N2} on {invoice.Subtotal:N2} ({invoice.DiscountReason ?? "no reason"})");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return Results.Created($"/api/v1/invoices/{invoice.Id}", invoice.ToDto(business.Currency));
        });

        // Search by invoice number, customer phone or name; filter by status and date.
        group.MapGet("/", async (
            string? q, OrderStatus? status, PaymentStatus? paymentStatus, DateTimeOffset? from, DateTimeOffset? to, int? take,
            LaundryDbContext db, CancellationToken ct) =>
        {
            var query = db.Invoices.AsNoTracking().Include(i => i.Lines).AsQueryable();
            var text = q?.Trim() ?? string.Empty;
            if (text.Length > 0)
            {
                var pattern = $"%{text}%";
                var digits = new string(text.Where(char.IsDigit).ToArray());
                var phonePattern = digits.Length >= 3 ? $"%{digits}%" : null;
                query = query.Where(i => EF.Functions.ILike(i.InvoiceNumber, pattern)
                                         || EF.Functions.ILike(i.CustomerName, pattern)
                                         || (phonePattern != null && EF.Functions.Like(i.CustomerPhone, phonePattern)));
            }
            if (status is not null) query = query.Where(i => i.Status == status);
            if (paymentStatus is not null) query = query.Where(i => i.PaymentStatus == paymentStatus);
            if (from is not null) query = query.Where(i => i.CreatedAtUtc >= from);
            if (to is not null) query = query.Where(i => i.CreatedAtUtc < to);

            var invoices = await query.OrderByDescending(i => i.CreatedAtUtc).Take(Math.Clamp(take ?? 50, 1, 200)).ToListAsync(ct);
            return Results.Ok(invoices.Select(i => i.ToSummaryDto()));
        });

        group.MapGet("/{id:guid}", async (Guid id, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var invoice = await LoadAsync(db, id, ct);
            if (invoice is null) return Results.NotFound(new { message = "Invoice not found." });
            return Results.Ok(invoice.ToDto(await CurrencyAsync(db, currentUser, ct)));
        });

        // Additional payments: deposit today, more tomorrow, balance on collection.
        group.MapPost("/{id:guid}/payments", async (Guid id, RecordPaymentRequest request, LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var invoice = await LoadAsync(db, id, ct, track: true);
            if (invoice is null) return Results.NotFound(new { message = "Invoice not found." });

            var payment = invoice.RecordPayment(request.Amount, request.Method, request.Reference, currentUser.ToActor(), DateTimeOffset.UtcNow);
            db.InvoicePayments.Add(payment);
            await db.SaveChangesAsync(ct);
            return Results.Ok(invoice.ToDto(await CurrencyAsync(db, currentUser, ct)));
        });

        group.MapPost("/{id:guid}/status", async (Guid id, ChangeStatusRequest request, LaundryDbContext db, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var invoice = await LoadAsync(db, id, ct, track: true);
            if (invoice is null) return Results.NotFound(new { message = "Invoice not found." });

            // Cancelling makes an order disappear from sales, so only an admin may do it (with a reason, audited).
            if (request.Status == OrderStatus.Cancelled)
            {
                if (!currentUser.IsBusinessAdmin)
                    return Results.Json(new { message = "Only a business admin can cancel an order." }, statusCode: 403);
                if (string.IsNullOrWhiteSpace(request.Note))
                    return Results.BadRequest(new { message = "Give a reason for cancelling this order." });
                AuditLog.Add(db, http, "invoice.cancelled", $"{invoice.InvoiceNumber} ({invoice.GrandTotal:N2}) cancelled: {request.Note}");
            }

            var change = invoice.ChangeStatus(request.Status, currentUser.ToActor(), DateTimeOffset.UtcNow, request.Note);
            db.InvoiceStatusChanges.Add(change);
            await db.SaveChangesAsync(ct);
            return Results.Ok(invoice.ToDto(await CurrencyAsync(db, currentUser, ct)));
        });

        // Collection point: the customer pays any outstanding balance and collects in one atomic step.
        group.MapPost("/{id:guid}/collect", async (Guid id, CollectRequest request, LaundryDbContext db, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var invoice = await LoadAsync(db, id, ct, track: true);
            if (invoice is null) return Results.NotFound(new { message = "Invoice not found." });

            var (payment, change) = invoice.Collect(request.Method, request.Reference, currentUser.ToActor(), DateTimeOffset.UtcNow);
            if (payment is not null)
            {
                db.InvoicePayments.Add(payment);
                AuditLog.Add(db, http, "invoice.collected", $"{invoice.InvoiceNumber}: balance {payment.Amount:N2} taken by {payment.Method} on collection");
            }
            db.InvoiceStatusChanges.Add(change);
            await db.SaveChangesAsync(ct);
            return Results.Ok(invoice.ToDto(await CurrencyAsync(db, currentUser, ct)));
        });

        group.MapGet("/{id:guid}/pdf", async (Guid id, LaundryDbContext db, CurrentUser currentUser, InvoicePdfGenerator generator, CancellationToken ct) =>
        {
            var invoice = await LoadAsync(db, id, ct);
            if (invoice is null) return Results.NotFound(new { message = "Invoice not found." });
            var business = await db.Businesses.AsNoTracking().FirstAsync(b => b.Id == currentUser.RequireTenantId(), ct);
            var bytes = generator.GeneratePdf(business, invoice);
            return Results.File(bytes, "application/pdf", $"{invoice.InvoiceNumber}.pdf");
        });

        group.MapGet("/{id:guid}/receipt", async (Guid id, int? width, LaundryDbContext db, CurrentUser currentUser, InvoicePdfGenerator generator, CancellationToken ct) =>
        {
            var invoice = await LoadAsync(db, id, ct);
            if (invoice is null) return Results.NotFound(new { message = "Invoice not found." });
            var business = await db.Businesses.AsNoTracking().FirstAsync(b => b.Id == currentUser.RequireTenantId(), ct);
            return Results.Text(generator.GenerateTextReceipt(business, invoice, width ?? 32), "text/plain; charset=utf-8");
        });

        return app;
    }

    private static Task<Invoice?> LoadAsync(LaundryDbContext db, Guid id, CancellationToken ct, bool track = false)
    {
        var query = db.Invoices.Include(i => i.Lines).Include(i => i.Payments).Include(i => i.StatusHistory).AsSplitQuery();
        if (!track) query = query.AsNoTracking();
        return query.FirstOrDefaultAsync(i => i.Id == id, ct);
    }

    private static async Task<string> CurrencyAsync(LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        await db.Businesses.AsNoTracking().Where(b => b.Id == currentUser.RequireTenantId()).Select(b => b.Currency).FirstAsync(ct);
}

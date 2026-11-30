using System.Globalization;
using System.Text;
using Laundry.Domain.Invoices;
using Laundry.Domain.Tenancy;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Laundry.Infrastructure.Documents;

/// <summary>
/// Renders a saved invoice. Callers must load the invoice from the database first, so the
/// document always reflects what was persisted (never unsaved screen data).
/// </summary>
public sealed class InvoicePdfGenerator
{
    // Nigeria (WAT) is UTC+1 all year round.
    private static readonly TimeSpan LocalOffset = TimeSpan.FromHours(1);
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-NG");

    static InvoicePdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GeneratePdf(Business business, Invoice invoice)
    {
        var currency = business.Currency;
        string Money(decimal v) => $"{currency} {v.ToString("N2", Culture)}";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Row(row =>
                {
                    row.RelativeItem().Column(col =>
                    {
                        col.Item().Text(business.Name).FontSize(18).Bold();
                        if (!string.IsNullOrWhiteSpace(business.BranchName))
                            col.Item().Text(business.BranchName);
                        if (!string.IsNullOrWhiteSpace(business.Address))
                            col.Item().Text(business.Address);
                        col.Item().Text($"Tel: {business.PhoneNumber}  ·  {business.Email}");
                    });
                    row.ConstantItem(180).AlignRight().Column(col =>
                    {
                        col.Item().AlignRight().Text("LAUNDRY INVOICE").FontSize(14).Bold();
                        col.Item().AlignRight().Text($"Invoice: {invoice.InvoiceNumber}");
                        col.Item().AlignRight().Text($"Date: {invoice.CreatedAtUtc.ToOffset(LocalOffset):dd/MM/yyyy HH:mm}");
                        col.Item().AlignRight().Text($"Status: {Humanize(invoice.Status)}");
                    });
                });

                page.Content().PaddingVertical(16).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text(t =>
                    {
                        t.Span("Customer: ").Bold();
                        t.Span($"{invoice.CustomerName} ({invoice.CustomerPhone})");
                    });
                    col.Item().Text(t =>
                    {
                        t.Span("Cashier: ").Bold();
                        t.Span(invoice.CreatedByName);
                    });

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(24);
                            c.RelativeColumn(5);
                            c.RelativeColumn(1);
                            c.RelativeColumn(2);
                            c.RelativeColumn(2);
                        });

                        table.Header(h =>
                        {
                            static IContainer HeaderCell(IContainer c) =>
                                c.BorderBottom(1).BorderColor(Colors.Grey.Medium).PaddingVertical(4);
                            h.Cell().Element(HeaderCell).Text("#").Bold();
                            h.Cell().Element(HeaderCell).Text("Item / Service").Bold();
                            h.Cell().Element(HeaderCell).AlignRight().Text("Qty").Bold();
                            h.Cell().Element(HeaderCell).AlignRight().Text("Price").Bold();
                            h.Cell().Element(HeaderCell).AlignRight().Text("Total").Bold();
                        });

                        var n = 1;
                        foreach (var line in invoice.Lines)
                        {
                            static IContainer BodyCell(IContainer c) =>
                                c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4);
                            table.Cell().Element(BodyCell).Text((n++).ToString(Culture));
                            table.Cell().Element(BodyCell).Text(line.Description);
                            table.Cell().Element(BodyCell).AlignRight().Text(line.Quantity.ToString("0.##", Culture));
                            table.Cell().Element(BodyCell).AlignRight().Text(Money(line.UnitPrice));
                            table.Cell().Element(BodyCell).AlignRight().Text(Money(line.LineTotal));
                        }
                    });

                    col.Item().AlignRight().Width(260).Column(totals =>
                    {
                        void Row(string label, string value, bool bold = false)
                        {
                            totals.Item().Row(r =>
                            {
                                var l = r.RelativeItem().Text(label);
                                var v = r.RelativeItem().AlignRight().Text(value);
                                if (bold) { l.Bold(); v.Bold(); }
                            });
                        }

                        Row("Subtotal", Money(invoice.Subtotal));
                        if (invoice.DiscountAmount > 0)
                            Row(string.IsNullOrWhiteSpace(invoice.DiscountReason) ? "Discount" : $"Discount ({invoice.DiscountReason})", $"-{Money(invoice.DiscountAmount)}");
                        Row($"VAT ({invoice.VatRatePercent.ToString("0.##", Culture)}%)", Money(invoice.VatAmount));
                        Row("Grand Total", Money(invoice.GrandTotal), bold: true);
                        Row("Amount Paid", Money(invoice.AmountPaid));
                        Row("Balance Due", Money(invoice.BalanceDue), bold: true);
                        Row("Payment Status", Humanize(invoice.PaymentStatus), bold: true);
                    });

                    if (invoice.Payments.Count > 0)
                    {
                        col.Item().PaddingTop(8).Text("Payment history").Bold();
                        foreach (var p in invoice.Payments.OrderBy(p => p.PaidAtUtc))
                        {
                            col.Item().Text(
                                $"{p.PaidAtUtc.ToOffset(LocalOffset):dd/MM/yyyy HH:mm}  ·  {Money(p.Amount)}  ·  {Humanize(p.Method)}  ·  received by {p.ReceivedByName}");
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(invoice.Notes))
                        col.Item().PaddingTop(8).Text($"Notes: {invoice.Notes}").Italic();
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("Thank you for your patronage. Please present this invoice when collecting your items.  ");
                    t.Span("Page ");
                    t.CurrentPageNumber();
                });
            });
        }).GeneratePdf();
    }

    /// <summary>Plain-text receipt for 58mm (32 chars) or 80mm (48 chars) thermal printers and WhatsApp sharing.</summary>
    public string GenerateTextReceipt(Business business, Invoice invoice, int width = 32)
    {
        width = width < 32 ? 32 : width;
        var sb = new StringBuilder();
        string Center(string s) => s.Length >= width ? s[..width] : s.PadLeft((width + s.Length) / 2).PadRight(width);
        string Pair(string l, string r)
        {
            var space = width - r.Length;
            if (l.Length > space - 1) l = l[..Math.Max(0, space - 1)];
            return l.PadRight(space) + r;
        }
        string M(decimal v) => v.ToString("N2", Culture);
        var rule = new string('-', width);

        sb.AppendLine(Center(business.Name));
        if (!string.IsNullOrWhiteSpace(business.BranchName)) sb.AppendLine(Center(business.BranchName));
        sb.AppendLine(Center($"Tel: {business.PhoneNumber}"));
        sb.AppendLine(rule);
        sb.AppendLine($"Invoice: {invoice.InvoiceNumber}");
        sb.AppendLine($"Date: {invoice.CreatedAtUtc.ToOffset(LocalOffset):dd/MM/yyyy HH:mm}");
        sb.AppendLine($"Customer: {invoice.CustomerName}");
        sb.AppendLine($"Phone: {invoice.CustomerPhone}");
        sb.AppendLine($"Cashier: {invoice.CreatedByName}");
        sb.AppendLine(rule);
        foreach (var line in invoice.Lines)
        {
            sb.AppendLine(line.Description);
            sb.AppendLine(Pair($"  {line.Quantity:0.##} x {M(line.UnitPrice)}", M(line.LineTotal)));
        }
        sb.AppendLine(rule);
        sb.AppendLine(Pair("Subtotal", M(invoice.Subtotal)));
        if (invoice.DiscountAmount > 0)
            sb.AppendLine(Pair("Discount", "-" + M(invoice.DiscountAmount)));
        sb.AppendLine(Pair($"VAT ({invoice.VatRatePercent:0.##}%)", M(invoice.VatAmount)));
        sb.AppendLine(Pair($"TOTAL ({business.Currency})", M(invoice.GrandTotal)));
        sb.AppendLine(Pair("Paid", M(invoice.AmountPaid)));
        sb.AppendLine(Pair("Balance", M(invoice.BalanceDue)));
        sb.AppendLine(Pair("Payment", Humanize(invoice.PaymentStatus)));
        sb.AppendLine(Pair("Order status", Humanize(invoice.Status)));
        sb.AppendLine(rule);
        sb.AppendLine(Center("Thank you!"));
        return sb.ToString();
    }

    private static string Humanize<TEnum>(TEnum value) where TEnum : struct, Enum => value switch
    {
        OrderStatus.QualityCheck => "Quality Check",
        OrderStatus.ReadyForCollection => "Ready for Collection",
        PaymentStatus.PartiallyPaid => "Partially Paid",
        PaymentMethod.BankTransfer => "Bank Transfer",
        PaymentMethod.Pos => "POS",
        _ => value.ToString()
    };
}

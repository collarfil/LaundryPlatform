using Laundry.Domain.Invoices;

namespace Laundry.Domain.UnitTests;

public class InvoiceTests
{
    private static readonly Actor Cashier = new(Guid.NewGuid(), "Attendant 01");
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    // The sample invoice from the business specification.
    private static Invoice SampleInvoice(decimal vat = 7.5m) => Invoice.Create(
        Guid.NewGuid(), Guid.NewGuid(), 1, "INV-000001", Guid.NewGuid(), "John Adebayo", "08030001122",
        [
            new InvoiceLineDraft(Guid.NewGuid(), "Shirt", Guid.NewGuid(), "Wash, Starch & Iron", 3, 500m),
            new InvoiceLineDraft(Guid.NewGuid(), "Trouser", Guid.NewGuid(), "Wash & Iron", 4, 600m)
        ],
        vat, Cashier, Now);

    [Fact]
    public void Sample_invoice_matches_specification_totals()
    {
        var invoice = SampleInvoice();
        invoice.RecordPayment(2000m, PaymentMethod.Cash, null, Cashier, Now);

        Assert.Equal(3900m, invoice.Subtotal);
        Assert.Equal(292.50m, invoice.VatAmount);
        Assert.Equal(4192.50m, invoice.GrandTotal);
        Assert.Equal(2000m, invoice.AmountPaid);
        Assert.Equal(2192.50m, invoice.BalanceDue);
        Assert.Equal(PaymentStatus.PartiallyPaid, invoice.PaymentStatus);
        Assert.Equal(["Shirt", "Trouser"], invoice.Lines.Select(l => l.GarmentName));
    }

    [Fact]
    public void Vat_can_be_disabled()
    {
        var invoice = SampleInvoice(vat: 0m);
        Assert.Equal(0m, invoice.VatAmount);
        Assert.Equal(3900m, invoice.GrandTotal);
    }

    [Fact]
    public void Pay_later_invoice_starts_unpaid_and_multiple_payments_settle_it()
    {
        var invoice = SampleInvoice();
        Assert.Equal(PaymentStatus.Unpaid, invoice.PaymentStatus);

        invoice.RecordPayment(2000m, PaymentMethod.Cash, null, Cashier, Now);
        invoice.RecordPayment(1000m, PaymentMethod.BankTransfer, "TRF123", Cashier, Now.AddDays(1));
        invoice.RecordPayment(1192.50m, PaymentMethod.Pos, null, Cashier, Now.AddDays(3));

        Assert.Equal(3, invoice.Payments.Count);
        Assert.Equal(0m, invoice.BalanceDue);
        Assert.Equal(PaymentStatus.Paid, invoice.PaymentStatus);
    }

    [Fact]
    public void Overpayment_is_rejected()
    {
        var invoice = SampleInvoice();
        Assert.Throws<InvalidOperationException>(() => invoice.RecordPayment(5000m, PaymentMethod.Cash, null, Cashier, Now));
    }

    [Fact]
    public void Status_moves_forward_only_and_collection_requires_full_payment()
    {
        var invoice = SampleInvoice();
        invoice.ChangeStatus(OrderStatus.Washing, Cashier, Now);
        Assert.Throws<InvalidOperationException>(() => invoice.ChangeStatus(OrderStatus.Sorting, Cashier, Now));

        invoice.ChangeStatus(OrderStatus.ReadyForCollection, Cashier, Now);
        Assert.Throws<InvalidOperationException>(() => invoice.ChangeStatus(OrderStatus.Collected, Cashier, Now));

        invoice.RecordPayment(invoice.BalanceDue, PaymentMethod.Cash, null, Cashier, Now);
        invoice.ChangeStatus(OrderStatus.Collected, Cashier, Now);

        Assert.Equal(OrderStatus.Collected, invoice.Status);
        Assert.Equal(4, invoice.StatusHistory.Count);
        Assert.Throws<InvalidOperationException>(() => invoice.ChangeStatus(OrderStatus.Cancelled, Cashier, Now));
    }

    [Fact]
    public void Collect_takes_the_full_outstanding_balance_and_leaves_zero()
    {
        var invoice = SampleInvoice();                       // pay later
        invoice.ChangeStatus(OrderStatus.ReadyForCollection, Cashier, Now);

        var (payment, _) = invoice.Collect(PaymentMethod.Pos, "POS-1", Cashier, Now.AddDays(3));

        Assert.NotNull(payment);
        Assert.Equal(4192.50m, payment!.Amount);
        Assert.Equal(0m, invoice.BalanceDue);
        Assert.Equal(PaymentStatus.Paid, invoice.PaymentStatus);
        Assert.Equal(OrderStatus.Collected, invoice.Status);
    }

    [Fact]
    public void Collect_on_fully_paid_order_records_no_extra_payment()
    {
        var invoice = SampleInvoice();
        invoice.RecordPayment(invoice.GrandTotal, PaymentMethod.Cash, null, Cashier, Now);
        var (payment, _) = invoice.Collect(PaymentMethod.Cash, null, Cashier, Now);
        Assert.Null(payment);
        Assert.Single(invoice.Payments);
    }

    [Fact]
    public void Invoice_requires_at_least_one_item()
    {
        Assert.Throws<InvalidOperationException>(() => Invoice.Create(
            Guid.NewGuid(), Guid.NewGuid(), 1, "INV-000001", Guid.NewGuid(), "A", "0803", [], 7.5m, Cashier, Now));
    }
}

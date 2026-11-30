using Laundry.Domain.Common;

namespace Laundry.Domain.Invoices;

public enum OrderStatus
{
    Received = 1,
    Sorting = 2,
    Washing = 3,
    Drying = 4,
    Ironing = 5,
    QualityCheck = 6,
    ReadyForCollection = 7,
    Collected = 8,
    Cancelled = 99
}

public enum PaymentStatus
{
    Unpaid = 1,
    PartiallyPaid = 2,
    Paid = 3
}

public enum PaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    Pos = 3,
    Other = 4
}

/// <summary>A priced line the caller wants on the invoice. Prices come from the price list, never from the client.</summary>
public sealed record InvoiceLineDraft(
    Guid GarmentItemId,
    string GarmentName,
    Guid ServiceTypeId,
    string ServiceName,
    decimal Quantity,
    decimal UnitPrice);

/// <summary>Who performed an action (for audit and cashier reports).</summary>
public sealed record Actor(Guid UserId, string Name);

/// <summary>
/// A laundry invoice. It doubles as the customer's order: it carries the order status pipeline
/// and the full payment history (every deposit and balance payment is its own record).
/// </summary>
public sealed class Invoice : Entity<Guid>, ITenantOwned
{
    private readonly List<InvoiceLine> _lines = [];
    private readonly List<InvoicePayment> _payments = [];
    private readonly List<InvoiceStatusChange> _statusHistory = [];

    public Guid TenantId { get; set; }
    public int SequenceNumber { get; private set; }
    public string InvoiceNumber { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }
    public string CustomerName { get; private set; } = string.Empty;
    public string CustomerPhone { get; private set; } = string.Empty;

    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ExpectedReadyAtUtc { get; private set; }
    public string? Notes { get; private set; }

    public decimal Subtotal { get; private set; }
    /// <summary>Discount given to the customer, deducted before VAT.</summary>
    public decimal DiscountAmount { get; private set; }
    public string? DiscountReason { get; private set; }
    /// <summary>Subtotal less discount: the amount VAT is charged on and the business's real sales figure.</summary>
    public decimal NetSales { get; private set; }
    public decimal VatRatePercent { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal GrandTotal { get; private set; }
    public decimal AmountPaid { get; private set; }
    public decimal BalanceDue { get; private set; }
    public PaymentStatus PaymentStatus { get; private set; }

    public OrderStatus Status { get; private set; }
    public DateTimeOffset StatusUpdatedAtUtc { get; private set; }
    public DateTimeOffset? CollectedAtUtc { get; private set; }

    public IReadOnlyList<InvoiceLine> Lines => _lines.OrderBy(l => l.LineNumber).ToList().AsReadOnly();
    public IReadOnlyList<InvoicePayment> Payments => _payments.AsReadOnly();
    public IReadOnlyList<InvoiceStatusChange> StatusHistory => _statusHistory.AsReadOnly();

    private Invoice()
    {
    }

    public static Invoice Create(
        Guid id,
        Guid tenantId,
        int sequenceNumber,
        string invoiceNumber,
        Guid customerId,
        string customerName,
        string customerPhone,
        IReadOnlyCollection<InvoiceLineDraft> lines,
        decimal vatRatePercent,
        Actor createdBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expectedReadyAtUtc = null,
        string? notes = null,
        decimal discountAmount = 0m,
        string? discountReason = null)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(createdBy);
        if (lines.Count == 0)
            throw new InvalidOperationException("An invoice needs at least one item.");
        if (customerId == Guid.Empty)
            throw new ArgumentException("Customer is required.", nameof(customerId));
        if (string.IsNullOrWhiteSpace(invoiceNumber))
            throw new ArgumentException("Invoice number is required.", nameof(invoiceNumber));
        if (vatRatePercent is < 0m or > 100m)
            throw new ArgumentOutOfRangeException(nameof(vatRatePercent));

        var invoice = new Invoice
        {
            Id = id,
            TenantId = tenantId,
            SequenceNumber = sequenceNumber,
            InvoiceNumber = invoiceNumber.Trim(),
            CustomerId = customerId,
            CustomerName = customerName.Trim(),
            CustomerPhone = customerPhone.Trim(),
            CreatedByUserId = createdBy.UserId,
            CreatedByName = createdBy.Name,
            CreatedAtUtc = createdAtUtc,
            ExpectedReadyAtUtc = expectedReadyAtUtc,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            VatRatePercent = vatRatePercent,
            Status = OrderStatus.Received,
            StatusUpdatedAtUtc = createdAtUtc
        };

        var lineNumber = 1;
        foreach (var draft in lines)
        {
            invoice._lines.Add(new InvoiceLine(Guid.NewGuid(), invoice.Id, lineNumber++, draft));
        }

        invoice._statusHistory.Add(new InvoiceStatusChange(
            Guid.NewGuid(), invoice.Id, null, OrderStatus.Received, createdBy, createdAtUtc, "Order received"));

        discountAmount = decimal.Round(discountAmount, 2, MidpointRounding.AwayFromZero);
        var subtotal = invoice._lines.Sum(l => l.LineTotal);
        if (discountAmount < 0m)
            throw new ArgumentOutOfRangeException(nameof(discountAmount), "Discount cannot be negative.");
        if (discountAmount > subtotal)
            throw new InvalidOperationException("Discount cannot be more than the invoice subtotal.");
        invoice.DiscountAmount = discountAmount;
        invoice.DiscountReason = discountAmount > 0 && !string.IsNullOrWhiteSpace(discountReason) ? discountReason.Trim() : null;

        invoice.RecalculateTotals();
        return invoice;
    }

    /// <summary>
    /// Records a payment (deposit, part payment or balance) against this invoice.
    /// Overpayment is rejected so the balance can never go negative.
    /// </summary>
    public InvoicePayment RecordPayment(
        decimal amount,
        PaymentMethod method,
        string? reference,
        Actor receivedBy,
        DateTimeOffset paidAtUtc)
    {
        ArgumentNullException.ThrowIfNull(receivedBy);
        if (Status == OrderStatus.Cancelled)
            throw new InvalidOperationException("Cannot take payment on a cancelled invoice.");

        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0m)
            throw new ArgumentOutOfRangeException(nameof(amount), "Payment amount must be greater than zero.");
        if (amount > BalanceDue)
            throw new InvalidOperationException(
                $"Payment of {amount:N2} is more than the balance due ({BalanceDue:N2}).");

        var payment = new InvoicePayment(Guid.NewGuid(), TenantId, Id, amount, method, reference, receivedBy, paidAtUtc);
        _payments.Add(payment);
        RecalculateTotals();
        return payment;
    }

    /// <summary>
    /// Moves the order forward in the pipeline (steps can be skipped, but never go backwards).
    /// An order can only be marked Collected once it is fully paid — use <see cref="Collect"/> to take the
    /// outstanding balance and release the clothes in one step.
    /// </summary>
    public InvoiceStatusChange ChangeStatus(
        OrderStatus next,
        Actor changedBy,
        DateTimeOffset changedAtUtc,
        string? note = null)
    {
        ArgumentNullException.ThrowIfNull(changedBy);

        if (Status is OrderStatus.Collected or OrderStatus.Cancelled)
            throw new InvalidOperationException($"Order is already {Status} and cannot change.");
        if (next == Status)
            throw new InvalidOperationException($"Order is already {Status}.");
        if (next != OrderStatus.Cancelled && next < Status)
            throw new InvalidOperationException($"Order cannot move back from {Status} to {next}.");
        if (next == OrderStatus.Cancelled && AmountPaid > 0m)
            throw new InvalidOperationException("Cannot cancel an invoice that already has payments recorded.");
        if (next == OrderStatus.Collected && BalanceDue > 0m)
            throw new InvalidOperationException(
                $"Customer still owes {BalanceDue:N2}. The balance must be paid before the clothes are released.");

        var change = new InvoiceStatusChange(Guid.NewGuid(), Id, Status, next, changedBy, changedAtUtc, note);
        _statusHistory.Add(change);

        Status = next;
        StatusUpdatedAtUtc = changedAtUtc;
        if (next == OrderStatus.Collected)
            CollectedAtUtc = changedAtUtc;

        return change;
    }

    /// <summary>
    /// Collection point: takes any outstanding balance in full (so the invoice ends Paid with 0.00 balance)
    /// and marks the order Collected. Returns the balance payment, or null if it was already fully paid.
    /// </summary>
    public (InvoicePayment? Payment, InvoiceStatusChange StatusChange) Collect(
        PaymentMethod method,
        string? reference,
        Actor collectedBy,
        DateTimeOffset atUtc)
    {
        if (Status is OrderStatus.Collected or OrderStatus.Cancelled)
            throw new InvalidOperationException($"Order is already {Status}.");

        var payment = BalanceDue > 0m
            ? RecordPayment(BalanceDue, method, reference, collectedBy, atUtc)
            : null;
        var change = ChangeStatus(OrderStatus.Collected, collectedBy, atUtc,
            payment is null ? "Collected by customer" : $"Balance of {payment.Amount:N2} paid on collection");
        return (payment, change);
    }

    private void RecalculateTotals()
    {
        Subtotal = _lines.Sum(l => l.LineTotal);
        NetSales = Subtotal - DiscountAmount;
        VatAmount = Round(NetSales * VatRatePercent / 100m);
        GrandTotal = NetSales + VatAmount;
        AmountPaid = _payments.Sum(p => p.Amount);
        BalanceDue = GrandTotal - AmountPaid;

        PaymentStatus = AmountPaid <= 0m
            ? PaymentStatus.Unpaid
            : BalanceDue <= 0m ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid;
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}

public sealed class InvoiceLine : Entity<Guid>
{
    public Guid InvoiceId { get; private set; }
    /// <summary>Position on the invoice, so printouts keep the order the attendant entered.</summary>
    public int LineNumber { get; private set; }
    public Guid GarmentItemId { get; private set; }
    public string GarmentName { get; private set; } = string.Empty;
    public Guid ServiceTypeId { get; private set; }
    public string ServiceName { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal LineTotal { get; private set; }

    public string Description => $"{GarmentName} – {ServiceName}";

    private InvoiceLine()
    {
    }

    internal InvoiceLine(Guid id, Guid invoiceId, int lineNumber, InvoiceLineDraft draft) : base(id)
    {
        if (draft.Quantity <= 0m)
            throw new ArgumentOutOfRangeException(nameof(draft), $"Quantity for {draft.GarmentName} must be greater than zero.");
        if (draft.Quantity > 10_000m)
            throw new ArgumentOutOfRangeException(nameof(draft), $"Quantity for {draft.GarmentName} is too large.");
        if (decimal.Round(draft.Quantity, 2) != draft.Quantity)
            throw new ArgumentOutOfRangeException(nameof(draft), $"Quantity for {draft.GarmentName} can have at most 2 decimal places (e.g. 2.5 kg).");
        if (draft.UnitPrice < 0m)
            throw new ArgumentOutOfRangeException(nameof(draft), "Unit price cannot be negative.");

        InvoiceId = invoiceId;
        LineNumber = lineNumber;
        GarmentItemId = draft.GarmentItemId;
        GarmentName = draft.GarmentName;
        ServiceTypeId = draft.ServiceTypeId;
        ServiceName = draft.ServiceName;
        Quantity = draft.Quantity;
        UnitPrice = draft.UnitPrice;
        LineTotal = decimal.Round(draft.Quantity * draft.UnitPrice, 2, MidpointRounding.AwayFromZero);
    }
}

public sealed class InvoicePayment : Entity<Guid>, ITenantOwned
{
    public Guid TenantId { get; set; }
    public Guid InvoiceId { get; private set; }
    public decimal Amount { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public Guid ReceivedByUserId { get; private set; }
    public string ReceivedByName { get; private set; } = string.Empty;
    public DateTimeOffset PaidAtUtc { get; private set; }

    private InvoicePayment()
    {
    }

    internal InvoicePayment(Guid id, Guid tenantId, Guid invoiceId, decimal amount, PaymentMethod method,
        string? reference, Actor receivedBy, DateTimeOffset paidAtUtc) : base(id)
    {
        TenantId = tenantId;
        InvoiceId = invoiceId;
        Amount = amount;
        Method = method;
        Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        ReceivedByUserId = receivedBy.UserId;
        ReceivedByName = receivedBy.Name;
        PaidAtUtc = paidAtUtc;
    }
}

public sealed class InvoiceStatusChange : Entity<Guid>
{
    public Guid InvoiceId { get; private set; }
    public OrderStatus? FromStatus { get; private set; }
    public OrderStatus ToStatus { get; private set; }
    public Guid ChangedByUserId { get; private set; }
    public string ChangedByName { get; private set; } = string.Empty;
    public DateTimeOffset ChangedAtUtc { get; private set; }
    public string? Note { get; private set; }

    private InvoiceStatusChange()
    {
    }

    internal InvoiceStatusChange(Guid id, Guid invoiceId, OrderStatus? from, OrderStatus to, Actor changedBy,
        DateTimeOffset changedAtUtc, string? note) : base(id)
    {
        InvoiceId = invoiceId;
        FromStatus = from;
        ToStatus = to;
        ChangedByUserId = changedBy.UserId;
        ChangedByName = changedBy.Name;
        ChangedAtUtc = changedAtUtc;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}

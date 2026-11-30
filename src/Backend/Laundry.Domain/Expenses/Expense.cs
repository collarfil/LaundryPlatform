using Laundry.Domain.Common;
using Laundry.Domain.Invoices;

namespace Laundry.Domain.Expenses;

/// <summary>Money spent running the laundry (detergent, diesel, rent, salaries...). Feeds the expenses and profit &amp; loss reports.</summary>
public sealed class Expense : Entity<Guid>, ITenantOwned
{
    public static readonly string[] SuggestedCategories =
    [
        "Detergent & Chemicals", "Diesel / Fuel", "Electricity", "Water", "Rent", "Salaries & Wages",
        "Transport & Logistics", "Repairs & Maintenance", "Packaging (Nylon, Hangers)", "Taxes & Levies", "Other"
    ];

    public Guid TenantId { get; set; }
    public DateTimeOffset SpentAtUtc { get; private set; }
    public string Category { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private Expense()
    {
    }

    public Expense(Guid id, Guid tenantId, DateTimeOffset spentAtUtc, string category, string description, decimal amount,
        PaymentMethod method, string? reference, Actor recordedBy, DateTimeOffset createdAtUtc) : base(id)
    {
        TenantId = tenantId;
        RecordedByUserId = recordedBy.UserId;
        RecordedByName = recordedBy.Name;
        CreatedAtUtc = createdAtUtc;
        Update(spentAtUtc, category, description, amount, method, reference);
    }

    public void Update(DateTimeOffset spentAtUtc, string category, string description, decimal amount, PaymentMethod method, string? reference)
    {
        if (string.IsNullOrWhiteSpace(category))
            category = "General"; // the simple expense form only asks for description, amount and date
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("Describe what the money was spent on.", nameof(description));
        if (amount <= 0m)
            throw new ArgumentOutOfRangeException(nameof(amount), "Expense amount must be greater than zero.");

        SpentAtUtc = spentAtUtc.ToUniversalTime(); // PostgreSQL timestamptz needs UTC; phones send +01:00
        Category = category.Trim();
        Description = description.Trim();
        Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        Method = method;
        Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
    }
}

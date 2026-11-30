using Laundry.Domain.Common;
using Laundry.Domain.Invoices;

namespace Laundry.Domain.Accounting;

/// <summary>
/// Money received that is NOT an invoice payment (e.g. sale of hangers, grant, owner top-up).
/// Invoice payments are counted automatically in the Income &amp; Expenditure statement.
/// </summary>
public sealed class Income : Entity<Guid>, ITenantOwned
{
    public Guid TenantId { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public string RecordedByName { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private Income()
    {
    }

    public Income(Guid id, Guid tenantId, DateTimeOffset receivedAtUtc, string description, decimal amount, Actor recordedBy, DateTimeOffset createdAtUtc)
        : base(id)
    {
        TenantId = tenantId;
        RecordedByUserId = recordedBy.UserId;
        RecordedByName = recordedBy.Name;
        CreatedAtUtc = createdAtUtc;
        Update(receivedAtUtc, description, amount);
    }

    public void Update(DateTimeOffset receivedAtUtc, string description, decimal amount)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("Describe the income.", nameof(description));
        if (amount <= 0m || amount > 1_000_000_000m)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be greater than zero.");

        ReceivedAtUtc = receivedAtUtc.ToUniversalTime(); // PostgreSQL timestamptz needs UTC; phones send +01:00
        Description = description.Trim().Length > 300 ? description.Trim()[..300] : description.Trim();
        Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    }
}

using Laundry.Domain.Accounting;
using Laundry.Domain.Expenses;
using Laundry.Domain.Invoices;

namespace Laundry.Domain.UnitTests;

public class AccountingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly Actor Owner = new(Guid.NewGuid(), "Owner");
    private static readonly DateTimeOffset LagosNoon = new(2026, 11, 30, 12, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void Income_date_from_a_phone_in_lagos_is_stored_as_utc()
    {
        var income = new Income(Guid.NewGuid(), Guid.NewGuid(), LagosNoon, "Sold hangers", 4000m, Owner, Now);

        Assert.Equal(TimeSpan.Zero, income.ReceivedAtUtc.Offset);
        Assert.Equal(LagosNoon, income.ReceivedAtUtc); // same moment in time
    }

    [Fact]
    public void Expense_date_from_a_phone_in_lagos_is_stored_as_utc()
    {
        var expense = new Expense(Guid.NewGuid(), Guid.NewGuid(), LagosNoon, "", "Diesel", 6000m, PaymentMethod.Cash, null, Owner, Now);

        Assert.Equal(TimeSpan.Zero, expense.SpentAtUtc.Offset);
        Assert.Equal("General", expense.Category);
    }

    [Theory]
    [InlineData("", 100)]
    [InlineData("Hangers", 0)]
    [InlineData("Hangers", -5)]
    public void Income_needs_a_description_and_a_positive_amount(string description, decimal amount)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Income(Guid.NewGuid(), Guid.NewGuid(), Now, description, amount, Owner, Now));
    }
}

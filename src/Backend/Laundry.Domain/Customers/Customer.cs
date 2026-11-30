using Laundry.Domain.Common;

namespace Laundry.Domain.Customers;

public sealed class Customer : Entity<Guid>, ITenantOwned
{
    public Guid TenantId { get; set; }
    public string FullName { get; private set; } = string.Empty;
    public string PhoneNumber { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Address { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    private Customer()
    {
    }

    public Customer(Guid id, Guid tenantId, string fullName, string phoneNumber, DateTimeOffset createdAtUtc,
        string? email = null, string? address = null, string? notes = null) : base(id)
    {
        TenantId = tenantId;
        CreatedAtUtc = createdAtUtc;
        Update(fullName, phoneNumber, email, address, notes);
    }

    public void Update(string fullName, string phoneNumber, string? email, string? address, string? notes)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Customer name is required.", nameof(fullName));
        var phone = NormalizePhone(phoneNumber);
        if (phone.Length < 7)
            throw new ArgumentException("A valid phone number is required.", nameof(phoneNumber));

        FullName = fullName.Trim();
        PhoneNumber = phone;
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    /// <summary>Keeps digits and a leading '+', so "0803 000 1122" and "08030001122" match.</summary>
    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return string.Empty;
        var trimmed = phone.Trim();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        return trimmed.StartsWith('+') ? "+" + digits : digits;
    }
}

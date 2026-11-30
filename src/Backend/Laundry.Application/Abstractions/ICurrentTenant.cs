namespace Laundry.Application.Abstractions;

/// <summary>Resolves the tenant (laundry business) of the signed-in user. Null for super admins and anonymous calls.</summary>
public interface ICurrentTenant
{
    Guid? TenantId { get; }
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string passwordHash);
}

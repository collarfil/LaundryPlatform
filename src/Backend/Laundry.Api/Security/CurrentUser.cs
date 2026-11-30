using System.Security.Claims;
using Laundry.Application.Abstractions;
using Laundry.Domain.Common;
using Laundry.Domain.Invoices;

namespace Laundry.Api.Security;

public static class AppClaims
{
    public const string UserId = "sub";
    public const string Name = "name";
    public const string Email = "email";
    public const string Role = "role";
    public const string TenantId = "tenant_id";
    public const string SecurityStamp = "sstamp";
}

public static class Policies
{
    public const string SuperAdmin = nameof(SuperAdmin);
    public const string BusinessAdmin = nameof(BusinessAdmin);
    /// <summary>Any business user: business admin or attendant.</summary>
    public const string Staff = nameof(Staff);
}

/// <summary>The signed-in user, read from the JWT. Also provides the tenant to the DbContext.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentTenant
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid UserId => Guid.TryParse(Find(AppClaims.UserId), out var id)
        ? id
        : throw new UnauthorizedAccessException("Not signed in.");

    public string Name => Find(AppClaims.Name) ?? "Unknown";

    public UserRole? Role => Enum.TryParse<UserRole>(Find(AppClaims.Role), out var role) ? role : null;

    public bool IsBusinessAdmin => Role == UserRole.BusinessAdmin;

    public Guid? TenantId => IsAuthenticated && Guid.TryParse(Find(AppClaims.TenantId), out var id) ? id : null;

    public Guid RequireTenantId() =>
        TenantId ?? throw new UnauthorizedAccessException("This action requires a business account.");

    public Actor ToActor() => new(UserId, Name);

    private string? Find(string type) => Principal?.FindFirst(type)?.Value;
}

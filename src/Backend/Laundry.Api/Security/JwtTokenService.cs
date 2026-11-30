using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Laundry.Domain.Common;
using Microsoft.IdentityModel.Tokens;

namespace Laundry.Api.Security;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "LaundryPlatform";
    public string Audience { get; set; } = "LaundryPlatform.Mobile";
    public string SigningKey { get; set; } = string.Empty;
    public int LifetimeHours { get; set; } = 12;

    public SymmetricSecurityKey GetKey()
    {
        if (string.IsNullOrWhiteSpace(SigningKey) || Encoding.UTF8.GetByteCount(SigningKey) < 32)
            throw new InvalidOperationException("Jwt:SigningKey must be configured and at least 32 characters long.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey));
    }
}

public sealed class JwtTokenService(JwtOptions options)
{
    public (string Token, DateTimeOffset ExpiresAtUtc) CreateToken(AppUser user)
    {
        var expires = DateTimeOffset.UtcNow.AddHours(options.LifetimeHours);
        var claims = new List<Claim>
        {
            new(AppClaims.UserId, user.Id.ToString()),
            new(AppClaims.Name, user.FullName),
            new(AppClaims.Email, user.Username),
            new(AppClaims.Role, user.Role.ToString()),
            new(AppClaims.SecurityStamp, user.SecurityStamp),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        if (user.TenantId is { } tenantId)
            claims.Add(new Claim(AppClaims.TenantId, tenantId.ToString()));

        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(options.GetKey(), SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

namespace Laundry.Domain.Common;

public sealed class AppUser : Entity<Guid>
{
    /// <summary>Null for platform super admins; the business id for business admins and attendants.</summary>
    public Guid? TenantId { get; private set; }
    public string FullName { get; private set; } = string.Empty;
    /// <summary>Login identifier (the user's email, lower-cased).</summary>
    public string Username { get; private set; } = string.Empty;
    public string? PhoneNumber { get; private set; }
    public string PasswordHash { get; private set; } = string.Empty;
    public UserRole Role { get; private set; } = UserRole.Attendant;
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? LastLoginAtUtc { get; private set; }

    /// <summary>Changes whenever access must be re-checked (password, role or status change). Old sign-in tokens stop working.</summary>
    public string SecurityStamp { get; private set; } = NewStamp();
    public int FailedLoginCount { get; private set; }
    public DateTimeOffset? LockoutEndUtc { get; private set; }

    /// <summary>Authenticator-app (TOTP) secret for two-step verification. Used for the super admin.</summary>
    public string? TotpSecret { get; private set; }
    public bool TotpEnabled { get; private set; }
    public long LastTotpStep { get; private set; }

    private AppUser()
    {
    }

    public AppUser(
        Guid id,
        Guid? tenantId,
        string fullName,
        string username,
        string passwordHash,
        UserRole role,
        DateTimeOffset createdAtUtc,
        string? phoneNumber = null,
        bool isActive = true) : base(id)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name is required.", nameof(fullName));
        if (string.IsNullOrWhiteSpace(username))
            throw new ArgumentException("Email/username is required.", nameof(username));
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("Password hash is required.", nameof(passwordHash));
        if (role == UserRole.SuperAdmin && tenantId is not null)
            throw new ArgumentException("A super admin cannot belong to a business.", nameof(tenantId));
        if (role != UserRole.SuperAdmin && tenantId is null)
            throw new ArgumentException("Business users must belong to a business.", nameof(tenantId));

        TenantId = tenantId;
        FullName = fullName.Trim();
        Username = NormalizeUsername(username);
        PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();
        PasswordHash = passwordHash;
        Role = role;
        CreatedAtUtc = createdAtUtc;
        IsActive = isActive;
    }

    public static string NormalizeUsername(string username) => username.Trim().ToLowerInvariant();

    public void ChangeRole(UserRole role)
    {
        if (role == UserRole.SuperAdmin)
            throw new InvalidOperationException("Business users cannot be promoted to super admin.");
        if (Role == role) return;
        Role = role;
        SecurityStamp = NewStamp();
    }

    public void SetActive(bool isActive)
    {
        if (IsActive == isActive) return;
        IsActive = isActive;
        SecurityStamp = NewStamp();
    }

    /// <summary>New password: every existing sign-in (on any phone) is signed out.</summary>
    public void ChangePasswordHash(string passwordHash)
    {
        PasswordHash = passwordHash;
        SecurityStamp = NewStamp();
        FailedLoginCount = 0;
        LockoutEndUtc = null;
    }

    public void RevokeAllSessions() => SecurityStamp = NewStamp();

    public void RecordLogin(DateTimeOffset atUtc)
    {
        LastLoginAtUtc = atUtc;
        FailedLoginCount = 0;
        LockoutEndUtc = null;
    }

    public bool IsLockedOut(DateTimeOffset nowUtc) => LockoutEndUtc is { } end && end > nowUtc;

    /// <summary>Counts a wrong password; after <paramref name="maxAttempts"/> the account is locked for <paramref name="lockFor"/>.</summary>
    public void RecordFailedLogin(DateTimeOffset nowUtc, int maxAttempts, TimeSpan lockFor)
    {
        FailedLoginCount++;
        if (FailedLoginCount >= maxAttempts)
        {
            LockoutEndUtc = nowUtc.Add(lockFor);
            FailedLoginCount = 0;
        }
    }

    public void StartTotpSetup(string secret)
    {
        if (TotpEnabled) throw new InvalidOperationException("Two-step verification is already on. Turn it off first.");
        TotpSecret = secret;
    }

    public void EnableTotp(long step)
    {
        if (string.IsNullOrEmpty(TotpSecret)) throw new InvalidOperationException("Start the two-step verification setup first.");
        TotpEnabled = true;
        LastTotpStep = step;
        SecurityStamp = NewStamp();
    }

    public void DisableTotp()
    {
        TotpEnabled = false;
        TotpSecret = null;
        LastTotpStep = 0;
        SecurityStamp = NewStamp();
    }

    /// <summary>Remembers the last accepted code so the same 6-digit code cannot be replayed.</summary>
    public void UseTotpStep(long step) => LastTotpStep = step;

    private static string NewStamp() => Guid.NewGuid().ToString("N");

    public void UpdateProfile(string fullName, string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Full name is required.", nameof(fullName));
        FullName = fullName.Trim();
        PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();
    }
}

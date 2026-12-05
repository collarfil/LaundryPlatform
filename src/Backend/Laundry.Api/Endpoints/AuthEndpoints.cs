using Laundry.Api.Contracts;
using Laundry.Api.Security;
using Laundry.Application.Abstractions;
using Laundry.Domain.Common;
using Laundry.Domain.Security;
using Laundry.Domain.Tenancy;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Endpoints;

public static class AuthEndpoints
{
    private const int MaxFailedLogins = 5;
    private static readonly TimeSpan BusinessLockout = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AdminLockout = TimeSpan.FromMinutes(30);
    private const string GenericLoginError = "Invalid email or password.";

    // Verifying against this when the user does not exist keeps response times equal,
    // so attackers cannot tell which emails have accounts.
    private static string? _dummyHash;

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").WithTags("Auth");

        // Step 1-3 of onboarding: create the business tenant (pending subscription) and its owner account.
        group.MapPost("/register-business", async (
            RegisterBusinessRequest request,
            LaundryDbContext db,
            IPasswordHasher hasher,
            JwtTokenService tokens,
            HttpContext http,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.BusinessName) || string.IsNullOrWhiteSpace(request.OwnerFullName)
                || string.IsNullOrWhiteSpace(request.PhoneNumber) || string.IsNullOrWhiteSpace(request.Email))
                return Results.BadRequest(new { message = "Business name, owner name, phone number and email are required." });
            if (!request.Email.Contains('@') || request.Email.Length > 200)
                return Results.BadRequest(new { message = "Enter a valid email address." });
            if (PasswordPolicy.Validate(request.Password, request.Email) is { } weak)
                return Results.BadRequest(new { message = weak });

            var username = AppUser.NormalizeUsername(request.Email);
            if (await db.Users.AnyAsync(u => u.Username == username, ct))
                return Results.Conflict(new { message = "An account with this email already exists. Please sign in." });

            var now = DateTimeOffset.UtcNow;
            var business = new Business(Guid.NewGuid(), request.BusinessName, request.OwnerFullName, request.Email, request.PhoneNumber, now);
            var owner = new AppUser(Guid.NewGuid(), business.Id, request.OwnerFullName, request.Email,
                hasher.Hash(request.Password), UserRole.BusinessAdmin, now, request.PhoneNumber);
            var subscription = new TenantSubscription(Guid.NewGuid(), business.Id, SubscriptionStatus.PendingPayment, now);

            db.Businesses.Add(business);
            db.Users.Add(owner);
            db.TenantSubscriptions.Add(subscription);
            // No items or prices are pre-loaded: the business admin sets up their own price list.
            owner.RecordLogin(now);
            AuditLog.Add(db, http, "business.registered", $"{business.Name} registered by {owner.Username}", business.Id, owner.Id, owner.FullName);
            await db.SaveChangesAsync(ct);

            var (token, expires) = tokens.CreateToken(owner);
            return Results.Ok(new AuthResponse(token, expires, await SessionBuilder.BuildAsync(db, owner, ct)));
        }).AllowAnonymous().RequireRateLimiting(RateLimits.Auth);

        // ONE sign-in for everybody: platform owner (super admin), business owners, cashiers and attendants.
        // The server decides where the user goes; the super admin keeps stricter protection.
        group.MapPost("/login", async (
            LoginRequest request,
            LaundryDbContext db,
            IPasswordHasher hasher,
            JwtTokenService tokens,
            HttpContext http,
            CancellationToken ct) =>
        {
            var username = AppUser.NormalizeUsername(request.Email ?? string.Empty);
            var user = await db.Users.FirstOrDefaultAsync(u => u.Username == username, ct);
            var now = DateTimeOffset.UtcNow;

            if (user is null)
            {
                hasher.Verify(request.Password ?? "", _dummyHash ??= hasher.Hash(Guid.NewGuid().ToString()));
                return Results.Json(new { message = GenericLoginError }, statusCode: 401);
            }

            var isOwner = user.Role == UserRole.SuperAdmin;
            if (isOwner && await OwnerAreaGuard.IsBlockedAsync(db, http, ct))
                return OwnerAreaGuard.BlockedResult();
            if (user.IsLockedOut(now))
                return Results.Json(new { message = isOwner
                    ? "Too many failed attempts. This account is locked for 30 minutes."
                    : "Too many wrong passwords. This account is locked for 15 minutes." }, statusCode: 429);

            if (!hasher.Verify(request.Password ?? string.Empty, user.PasswordHash))
            {
                user.RecordFailedLogin(now, MaxFailedLogins, isOwner ? AdminLockout : BusinessLockout);
                if (isOwner)
                    AuditLog.Add(db, http, user.IsLockedOut(now) ? "admin.login.locked" : "admin.login.failed", "Wrong password", null, user.Id, user.FullName);
                else if (user.IsLockedOut(now))
                    AuditLog.Add(db, http, "login.locked", $"{user.Username} locked after {MaxFailedLogins} wrong passwords", user.TenantId, user.Id, user.FullName);
                await db.SaveChangesAsync(ct);
                return Results.Json(new { message = GenericLoginError }, statusCode: 401);
            }
            if (!user.IsActive)
                return Results.Json(new { message = "Your account has been deactivated. Contact your manager." }, statusCode: 403);

            if (user.TotpEnabled)
            {
                if (string.IsNullOrWhiteSpace(request.Code))
                    return Results.Json(new { code = "TOTP_REQUIRED", message = "Enter the 6-digit code from your authenticator app." }, statusCode: 401);
                var step = Totp.Verify(user.TotpSecret!, request.Code, now, user.LastTotpStep);
                if (step is null)
                {
                    user.RecordFailedLogin(now, MaxFailedLogins, AdminLockout);
                    AuditLog.Add(db, http, "admin.login.failed", "Wrong authenticator code", user.TenantId, user.Id, user.FullName);
                    await db.SaveChangesAsync(ct);
                    return Results.Json(new { code = "TOTP_REQUIRED", message = "That code is wrong or expired. Try the next code." }, statusCode: 401);
                }
                user.UseTotpStep(step.Value);
            }

            user.RecordLogin(now);
            if (isOwner)
                AuditLog.Add(db, http, "admin.login", user.TotpEnabled ? "Signed in (2-step verified)" : "Signed in", null, user.Id, user.FullName);
            await db.SaveChangesAsync(ct);

            var (token, expires) = tokens.CreateToken(user);
            return Results.Ok(new AuthResponse(token, expires, await SessionBuilder.BuildAsync(db, user, ct)));
        }).AllowAnonymous().RequireRateLimiting(RateLimits.Auth);

        // ---- Platform owner (super admin): one-time registration ----

        // Tells the app whether to offer Register (no owner yet) or only Sign In.
        group.MapGet("/admin/status", async (LaundryDbContext db, IConfiguration config, HttpContext http, CancellationToken ct) =>
            Results.Ok(new OwnerStatusDto(
                await db.Users.AnyAsync(u => u.Role == UserRole.SuperAdmin, ct),
                !string.IsNullOrWhiteSpace(config["SuperAdmin:SetupKey"]),
                await OwnerAreaGuard.IsBlockedAsync(db, http, ct))))
            .AllowAnonymous().RequireRateLimiting(RateLimits.Auth);

        // Called when someone taps "Register as Super Admin" on the shared Register screen.
        // If the owner already exists the attempt is FLAGGED (security log with device + IP) and the person is told
        // to register as a tenant instead. Not barred here: tenants tapping the wrong button by mistake is common.
        group.MapPost("/admin/register-intent", async (LaundryDbContext db, IConfiguration config, HttpContext http, CancellationToken ct) =>
        {
            if (await OwnerAreaGuard.IsBlockedAsync(db, http, ct))
                return OwnerAreaGuard.BlockedResult();

            if (await db.Users.AnyAsync(u => u.Role == UserRole.SuperAdmin, ct))
            {
                AuditLog.Add(db, http, "admin.register.flagged",
                    $"Someone tried to start super admin registration although the owner exists (device {OwnerAreaGuard.DeviceId(http) ?? "unknown"}, IP {OwnerAreaGuard.Ip(http) ?? "unknown"})",
                    userName: "unknown");
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { allowed = false, message = "A super admin already exists. You can only register as a tenant (laundry business)." });
            }

            return Results.Ok(new { allowed = true, setupKeyRequired = !string.IsNullOrWhiteSpace(config["SuperAdmin:SetupKey"]) });
        }).AllowAnonymous().RequireRateLimiting(RateLimits.Auth);

        // Registers THE platform owner. Works exactly once. Every later attempt is refused, recorded with the
        // device ID and IP, and that device/IP is barred from the owner area for 30 days.
        group.MapPost("/admin/register", async (
            OwnerRegisterRequest request,
            LaundryDbContext db,
            IPasswordHasher hasher,
            JwtTokenService tokens,
            IConfiguration config,
            IHostEnvironment env,
            HttpContext http,
            CancellationToken ct) =>
        {
            if (await OwnerAreaGuard.IsBlockedAsync(db, http, ct))
                return OwnerAreaGuard.BlockedResult();

            if (await db.Users.AnyAsync(u => u.Role == UserRole.SuperAdmin, ct))
            {
                OwnerAreaGuard.Block(db, http, $"Tried to register a second platform owner as '{request.Email}'");
                await db.SaveChangesAsync(ct);
                return Results.Json(new
                {
                    code = "DEVICE_BLOCKED",
                    message = "The platform owner is already registered. This attempt has been recorded and this device has been barred."
                }, statusCode: StatusCodes.Status403Forbidden);
            }

            // The setup key proves you control the server, so nobody else can grab the owner account first.
            var setupKey = config["SuperAdmin:SetupKey"];
            if (string.IsNullOrWhiteSpace(setupKey) && !env.IsDevelopment())
                return Results.Json(new { message = "Owner registration is not configured. Set SuperAdmin__SetupKey on the server." }, statusCode: 503);
            // Forgiving comparison: case, spaces and dashes are ignored ("cw58ay fqd9 uvag" == "CW-58AY-FQD9-UVAG").
            static string NormalizeKey(string? k) => new string((k ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(setupKey) &&
                !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.UTF8.GetBytes(NormalizeKey(setupKey)),
                    System.Text.Encoding.UTF8.GetBytes(NormalizeKey(request.SetupKey))))
            {
                AuditLog.Add(db, http, "admin.register.badkey", $"Wrong setup key for '{request.Email}'", userName: "unknown");
                await db.SaveChangesAsync(ct);

                var device = OwnerAreaGuard.DeviceId(http);
                var ip = OwnerAreaGuard.Ip(http);
                // Count wrong keys in the last hour, but only since this device's last lifted bar (a fresh start).
                var since = DateTimeOffset.UtcNow.AddHours(-1);
                var lastLift = await db.BlockedClients
                    .Where(b => b.LiftedAtUtc != null && ((device != null && b.DeviceId == device) || (device == null && b.IpAddress == ip)))
                    .MaxAsync(b => b.LiftedAtUtc, ct);
                if (lastLift is { } lifted && lifted > since) since = lifted;
                var recentFailures = await db.AuditEvents.CountAsync(a => a.Action == "admin.register.badkey" && a.AtUtc > since
                    && ((device != null && a.DeviceId == device) || (ip != null && a.IpAddress == ip)), ct);
                if (recentFailures >= 3)
                {
                    OwnerAreaGuard.Block(db, http, "3 wrong owner setup keys within an hour");
                    await db.SaveChangesAsync(ct);
                    return OwnerAreaGuard.BlockedResult();
                }
                return Results.Json(new { message = $"Wrong setup key. {3 - recentFailures} attempt(s) left before this device is barred." }, statusCode: 401);
            }

            if (string.IsNullOrWhiteSpace(request.FullName) || string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
                return Results.BadRequest(new { message = "Enter your full name and a valid email address." });
            if (PasswordPolicy.Validate(request.Password, request.Email) is { } weak)
                return Results.BadRequest(new { message = weak });
            var username = AppUser.NormalizeUsername(request.Email);
            if (await db.Users.AnyAsync(u => u.Username == username, ct))
                return Results.Conflict(new { message = "That email is already used by a business account. Use a different email for the platform owner." });

            var now = DateTimeOffset.UtcNow;
            var owner = new AppUser(Guid.NewGuid(), null, request.FullName, request.Email, hasher.Hash(request.Password), UserRole.SuperAdmin, now);
            owner.RecordLogin(now);
            db.Users.Add(owner);
            AuditLog.Add(db, http, "admin.registered", "Platform owner registered", null, owner.Id, owner.FullName);
            await db.SaveChangesAsync(ct); // the single-owner unique index stops a simultaneous second registration

            var (token, expires) = tokens.CreateToken(owner);
            return Results.Ok(new AuthResponse(token, expires, await SessionBuilder.BuildAsync(db, owner, ct)));
        }).AllowAnonymous().RequireRateLimiting(RateLimits.Auth);

        // Changing your password signs out every other phone using your account.
        group.MapPost("/change-password", async (ChangePasswordRequest request, LaundryDbContext db, IPasswordHasher hasher,
            JwtTokenService tokens, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct);
            if (user is null) return Results.Unauthorized();
            if (!hasher.Verify(request.CurrentPassword ?? "", user.PasswordHash))
                return Results.BadRequest(new { message = "Your current password is incorrect." });
            if (PasswordPolicy.Validate(request.NewPassword, user.Username) is { } weak)
                return Results.BadRequest(new { message = weak });
            if (request.NewPassword == request.CurrentPassword)
                return Results.BadRequest(new { message = "The new password must be different from the current one." });

            user.ChangePasswordHash(hasher.Hash(request.NewPassword));
            AuditLog.Add(db, http, "password.changed", "Changed own password (other sessions signed out)");
            await db.SaveChangesAsync(ct);

            // Fresh token for this phone so the user stays signed in here.
            var (token, expires) = tokens.CreateToken(user);
            return Results.Ok(new AuthResponse(token, expires, await SessionBuilder.BuildAsync(db, user, ct)));
        }).RequireAuthorization().RequireRateLimiting(RateLimits.Auth);

        // Lost or stolen phone: ends every session of this account on every phone (including this one).
        group.MapPost("/logout-all", async (LaundryDbContext db, CurrentUser currentUser, HttpContext http, CancellationToken ct) =>
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct);
            if (user is null) return Results.Unauthorized();
            user.RevokeAllSessions();
            AuditLog.Add(db, http, "sessions.revoked", "Signed out of all devices");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting(RateLimits.Auth);

        // ---- Two-step verification (authenticator app) for the platform owner ----
        group.MapGet("/admin/2fa", async (LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == currentUser.UserId, ct);
            return Results.Ok(new { enabled = user.TotpEnabled });
        }).RequireAuthorization(Policies.SuperAdmin);

        group.MapPost("/admin/2fa/setup", async (LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var user = await db.Users.FirstAsync(u => u.Id == currentUser.UserId, ct);
            var secret = Totp.NewSecret();
            user.StartTotpSetup(secret);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new TotpSetupDto(secret, Totp.ProvisioningUri("Clean Wash Admin", user.Username, secret)));
        }).RequireAuthorization(Policies.SuperAdmin).RequireRateLimiting(RateLimits.Auth);

        group.MapPost("/admin/2fa/enable", async (TotpCodeRequest request, LaundryDbContext db, CurrentUser currentUser,
            JwtTokenService tokens, HttpContext http, CancellationToken ct) =>
        {
            var user = await db.Users.FirstAsync(u => u.Id == currentUser.UserId, ct);
            if (string.IsNullOrEmpty(user.TotpSecret))
                return Results.BadRequest(new { message = "Start the setup first." });
            var step = Totp.Verify(user.TotpSecret, request.Code, DateTimeOffset.UtcNow, user.LastTotpStep);
            if (step is null)
                return Results.BadRequest(new { message = "That code is wrong. Check the time on your phone and try the next code." });

            user.EnableTotp(step.Value);
            AuditLog.Add(db, http, "admin.2fa.enabled", "Two-step verification turned on");
            await db.SaveChangesAsync(ct);
            var (token, expires) = tokens.CreateToken(user);
            return Results.Ok(new AuthResponse(token, expires, await SessionBuilder.BuildAsync(db, user, ct)));
        }).RequireAuthorization(Policies.SuperAdmin).RequireRateLimiting(RateLimits.Auth);

        group.MapPost("/admin/2fa/disable", async (TotpCodeRequest request, LaundryDbContext db, CurrentUser currentUser,
            JwtTokenService tokens, HttpContext http, CancellationToken ct) =>
        {
            var user = await db.Users.FirstAsync(u => u.Id == currentUser.UserId, ct);
            if (!user.TotpEnabled) return Results.BadRequest(new { message = "Two-step verification is not on." });
            if (Totp.Verify(user.TotpSecret!, request.Code, DateTimeOffset.UtcNow, user.LastTotpStep) is null)
                return Results.BadRequest(new { message = "That code is wrong." });

            user.DisableTotp();
            AuditLog.Add(db, http, "admin.2fa.disabled", "Two-step verification turned off");
            await db.SaveChangesAsync(ct);
            var (token, expires) = tokens.CreateToken(user);
            return Results.Ok(new AuthResponse(token, expires, await SessionBuilder.BuildAsync(db, user, ct)));
        }).RequireAuthorization(Policies.SuperAdmin).RequireRateLimiting(RateLimits.Auth);

        group.MapGet("/me", async (LaundryDbContext db, CurrentUser currentUser, CancellationToken ct) =>
        {
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct);
            return user is null ? Results.Unauthorized() : Results.Ok(await SessionBuilder.BuildAsync(db, user, ct));
        }).RequireAuthorization();

        return app;
    }
}

public static class SessionBuilder
{
    public static async Task<SessionDto> BuildAsync(LaundryDbContext db, AppUser user, CancellationToken ct)
    {
        if (user.TenantId is not { } tenantId)
            return new SessionDto(user.ToDto(), null, null);

        var business = await db.Businesses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == tenantId, ct);
        var subscription = await db.TenantSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        SubscriptionPlan? plan = null;
        if (subscription?.SubscriptionPlanId is { } planId)
            plan = await db.SubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == planId, ct);

        return new SessionDto(user.ToDto(), business?.ToDto(), subscription?.ToDto(plan, DateTimeOffset.UtcNow));
    }
}

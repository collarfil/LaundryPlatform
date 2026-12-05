using System.Text.Json;
using Laundry.Mobile.Models;

namespace Laundry.Mobile.Services;

/// <summary>Holds the signed-in user's token and session (user, business, subscription) and persists it securely.</summary>
public sealed class SessionService
{
    private const string TokenKey = "auth_token";
    private const string ExpiryKey = "auth_expiry";
    private const string SessionKey = "auth_session";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string? Token { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public SessionDto? Session { get; private set; }

    public bool IsSignedIn => !string.IsNullOrEmpty(Token) && ExpiresAtUtc > DateTimeOffset.UtcNow && Session is not null;
    public bool IsSuperAdmin => Session?.User.Role == "SuperAdmin";
    public bool IsBusinessAdmin => Session?.User.Role == "BusinessAdmin";
    public bool HasActiveBusinessAccess =>
        Session?.Business is { Status: not "Suspended" } && Session.Subscription?.HasActiveAccess == true;
    public string Currency => Session?.Business?.Currency ?? "NGN";

    public async Task SaveAsync(AuthResponse auth)
    {
        Token = auth.Token;
        ExpiresAtUtc = auth.ExpiresAtUtc;
        Session = auth.Session;
        await SetSecureAsync(TokenKey, auth.Token);
        Preferences.Default.Set(ExpiryKey, auth.ExpiresAtUtc.ToUnixTimeSeconds());
        // Names, emails and phone numbers stay in the encrypted keystore, not in plain app storage.
        await SetSecureAsync(SessionKey, JsonSerializer.Serialize(auth.Session, Json));
    }

    public void UpdateSession(SessionDto session)
    {
        Session = session;
        _ = SetSecureAsync(SessionKey, JsonSerializer.Serialize(session, Json));
    }

    public async Task RestoreAsync()
    {
        Token = await GetSecureAsync(TokenKey);
        ExpiresAtUtc = DateTimeOffset.FromUnixTimeSeconds(Preferences.Default.Get(ExpiryKey, 0L));
        var raw = await GetSecureAsync(SessionKey) ?? string.Empty;
        if (string.IsNullOrEmpty(raw))
        {
            // One-time move from older app versions that kept the session in plain storage.
            raw = Preferences.Default.Get(SessionKey, string.Empty);
            if (!string.IsNullOrEmpty(raw))
            {
                await SetSecureAsync(SessionKey, raw);
                Preferences.Default.Remove(SessionKey);
            }
        }
        try
        {
            Session = string.IsNullOrEmpty(raw) ? null : JsonSerializer.Deserialize<SessionDto>(raw, Json);
        }
        catch (JsonException)
        {
            Session = null;
        }
    }

    public void Clear()
    {
        Token = null;
        Session = null;
        ExpiresAtUtc = default;
        try
        {
            SecureStorage.Default.Remove(TokenKey);
            SecureStorage.Default.Remove(SessionKey);
        }
        catch { /* not available */ }
        Preferences.Default.Remove(TokenKey);
        Preferences.Default.Remove(ExpiryKey);
        Preferences.Default.Remove(SessionKey);
        AppLockService.ClearForSignOut();
        DeleteCachedDocuments(TimeSpan.Zero);
    }

    /// <summary>
    /// Invoices, reports and CSV exports are written to the app cache before sharing. They contain customer
    /// names, phones and amounts, so they are deleted on sign-out and when older than a day.
    /// </summary>
    public static void DeleteCachedDocuments(TimeSpan olderThan)
    {
        try
        {
            var cutoff = DateTime.UtcNow - olderThan;
            foreach (var file in Directory.EnumerateFiles(FileSystem.CacheDirectory))
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext is ".pdf" or ".csv" or ".txt" && File.GetLastWriteTimeUtc(file) <= cutoff)
                    File.Delete(file);
            }
        }
        catch { /* best effort */ }
    }

    // SecureStorage can fail on some emulators without a lock screen; fall back to Preferences there.
    private static async Task SetSecureAsync(string key, string value)
    {
#if DEBUG
        try { await SecureStorage.Default.SetAsync(key, value); }
        catch { Preferences.Default.Set(key, value); }
#else
        // Release: the sign-in token only ever lives in the phone's encrypted keystore.
        await SecureStorage.Default.SetAsync(key, value);
#endif
    }

    private static async Task<string?> GetSecureAsync(string key)
    {
        try
        {
            var v = await SecureStorage.Default.GetAsync(key);
            if (!string.IsNullOrEmpty(v)) return v;
        }
        catch { /* fall through */ }
#if DEBUG
        var p = Preferences.Default.Get(key, string.Empty);
        return string.IsNullOrEmpty(p) ? null : p;
#else
        return null;
#endif
    }
}

/// <summary>Random ID for this app install (not tied to the phone's hardware), sent so the server can record and bar devices.</summary>
public static class DeviceIdentity
{
    private const string Key = "device_install_id";

    public static string Id
    {
        get
        {
            var id = Preferences.Default.Get(Key, string.Empty);
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N");
                Preferences.Default.Set(Key, id);
            }
            return id;
        }
    }
}

/// <summary>Adds the bearer token and the device install ID to every API request.</summary>
public sealed class AuthHeaderHandler(SessionService session) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.TryAddWithoutValidation("X-Device-Id", DeviceIdentity.Id);
        if (!string.IsNullOrEmpty(session.Token))
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.Token);
        return base.SendAsync(request, cancellationToken);
    }
}

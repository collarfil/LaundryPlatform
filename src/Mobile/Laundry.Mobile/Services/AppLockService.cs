using System.Security.Cryptography;
using Laundry.Mobile.Pages;

namespace Laundry.Mobile.Services;

/// <summary>
/// Optional PIN lock for shared counter phones. When on, the app asks for the PIN on every cold start and
/// whenever it comes back from the background after the chosen time. 5 wrong PINs sign the user out
/// (they must then use their full password). The PIN is never stored: only a salted PBKDF2 hash, in the
/// phone's encrypted keystore, tied to the signed-in user.
/// </summary>
public static class AppLockService
{
    private const string PinKey = "applock_pin";          // "userId|salt|hash" (base64), SecureStorage
    private const string MinutesKey = "applock_minutes";   // Preferences
    private const string FailuresKey = "applock_failures"; // Preferences
    public const int MaxFailures = 5;
    private const int Iterations = 120_000;

    public static readonly (string Label, int Minutes)[] TimeoutOptions =
        [("Immediately", 0), ("After 1 minute", 1), ("After 5 minutes", 5), ("After 15 minutes", 15)];

    private static DateTimeOffset? _backgroundedAt;
    private static bool _showing;

    public static int LockAfterMinutes
    {
        get => Preferences.Default.Get(MinutesKey, 1);
        set => Preferences.Default.Set(MinutesKey, value);
    }

    public static string LockAfterLabel => TimeoutOptions.FirstOrDefault(o => o.Minutes == LockAfterMinutes).Label ?? $"After {LockAfterMinutes} min";

    public static async Task<bool> IsEnabledAsync(Guid? userId)
    {
        var stored = await ReadAsync();
        return userId is { } id && stored is not null && stored.Split('|')[0] == id.ToString("N");
    }

    public static bool IsValidPin(string? pin) => pin is { Length: >= 4 and <= 6 } && pin.All(char.IsDigit);

    public static async Task SetPinAsync(Guid userId, string pin)
    {
        if (!IsValidPin(pin)) throw new ArgumentException("The PIN must be 4 to 6 digits.");
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, Iterations, HashAlgorithmName.SHA256, 32);
        await WriteAsync($"{userId:N}|{Convert.ToBase64String(salt)}|{Convert.ToBase64String(hash)}");
        Preferences.Default.Set(FailuresKey, 0);
    }

    public static async Task<bool> VerifyAsync(string pin)
    {
        var parts = (await ReadAsync())?.Split('|');
        if (parts is not { Length: 3 }) return false;
        var actual = Rfc2898DeriveBytes.Pbkdf2(pin, Convert.FromBase64String(parts[1]), Iterations, HashAlgorithmName.SHA256, 32);
        var ok = CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(parts[2]));
        Preferences.Default.Set(FailuresKey, ok ? 0 : Failures + 1);
        return ok;
    }

    public static int Failures => Preferences.Default.Get(FailuresKey, 0);

    public static void Disable()
    {
        try { SecureStorage.Default.Remove(PinKey); } catch { /* not available */ }
        Preferences.Default.Remove(PinKey);
        Preferences.Default.Remove(FailuresKey);
    }

    /// <summary>Signing out removes the PIN: the next person signs in with a password and sets their own.</summary>
    public static void ClearForSignOut() => Disable();

    // ---- Lifecycle (wired in App.CreateWindow) ----

    public static void OnBackgrounded() => _backgroundedAt = DateTimeOffset.UtcNow;

    public static async Task OnResumedAsync(SessionService session)
    {
        var since = _backgroundedAt;
        _backgroundedAt = null;
        if (since is null || DateTimeOffset.UtcNow - since.Value < TimeSpan.FromMinutes(LockAfterMinutes)) return;
        await LockIfEnabledAsync(session);
    }

    /// <summary>Shows the lock screen if the signed-in user has a PIN. Returns after it is unlocked or the user signed out.</summary>
    public static async Task LockIfEnabledAsync(SessionService session)
    {
        if (_showing || !session.IsSignedIn || !await IsEnabledAsync(session.Session?.User.Id)) return;
        _showing = true;
        try
        {
            var page = new AppLockPage(session);
            await MainThread.InvokeOnMainThreadAsync(() => Shell.Current.Navigation.PushModalAsync(page, false));
            await page.Unlocked;
        }
        finally
        {
            _showing = false;
        }
    }

    private static async Task<string?> ReadAsync()
    {
        try
        {
            var v = await SecureStorage.Default.GetAsync(PinKey);
            if (!string.IsNullOrEmpty(v)) return v;
        }
        catch { /* fall through */ }
#if DEBUG
        var p = Preferences.Default.Get(PinKey, string.Empty);
        return string.IsNullOrEmpty(p) ? null : p;
#else
        return null;
#endif
    }

    private static async Task WriteAsync(string value)
    {
#if DEBUG
        try { await SecureStorage.Default.SetAsync(PinKey, value); }
        catch { Preferences.Default.Set(PinKey, value); }
#else
        await SecureStorage.Default.SetAsync(PinKey, value);
#endif
    }

    /// <summary>Settings flow: turn on, change the PIN, change the timeout, or turn off.</summary>
    public static async Task ManageAsync(Page page, SessionService session)
    {
        var userId = session.Session?.User.Id;
        if (userId is null) return;

        if (!await IsEnabledAsync(userId))
        {
            if (await AskNewPinAsync(page, "Turn On App Lock",
                    "Choose a 4–6 digit PIN. The app will ask for it when opened and after it has been in the background. " +
                    "5 wrong PINs sign you out.") is { } pin)
            {
                await SetPinAsync(userId.Value, pin);
                await page.DisplayAlertAsync("App Lock", $"App lock is on. It locks {LockAfterLabel.ToLowerInvariant()} in the background.", "OK");
            }
            return;
        }

        var choice = await page.DisplayActionSheetAsync($"App Lock: ON ({LockAfterLabel.ToLowerInvariant()})", "Close", "Turn Off App Lock",
            "Change PIN", "Change When It Locks");
        switch (choice)
        {
            case "Change PIN":
                if (!await ConfirmCurrentPinAsync(page)) return;
                if (await AskNewPinAsync(page, "Change PIN", "Choose a new 4–6 digit PIN.") is { } pin)
                {
                    await SetPinAsync(userId.Value, pin);
                    await page.DisplayAlertAsync("App Lock", "PIN changed.", "OK");
                }
                break;
            case "Change When It Locks":
                var labels = TimeoutOptions.Select(o => o.Label).ToArray();
                var picked = await page.DisplayActionSheetAsync("Lock the app when it has been in the background…", "Cancel", null, labels);
                var option = TimeoutOptions.FirstOrDefault(o => o.Label == picked);
                if (option.Label is not null) LockAfterMinutes = option.Minutes;
                break;
            case "Turn Off App Lock":
                if (!await ConfirmCurrentPinAsync(page)) return;
                Disable();
                await page.DisplayAlertAsync("App Lock", "App lock is off.", "OK");
                break;
        }
    }

    private static async Task<bool> ConfirmCurrentPinAsync(Page page)
    {
        var form = await FormPage.ShowAsync("Enter Current PIN",
            [new FormField("pin", "Current PIN", Keyboard: Keyboard.Numeric, IsPassword: true)], "Continue");
        if (form is null) return false;
        if (await VerifyAsync(form["pin"])) return true;
        await page.DisplayAlertAsync("App Lock", "That PIN is wrong.", "OK");
        return false;
    }

    private static async Task<string?> AskNewPinAsync(Page page, string title, string subtitle)
    {
        var form = await FormPage.ShowAsync(title,
        [
            new FormField("pin", "New PIN (4–6 digits)", Keyboard: Keyboard.Numeric, IsPassword: true),
            new FormField("confirm", "Type the PIN again", Keyboard: Keyboard.Numeric, IsPassword: true)
        ], "Save PIN", subtitle);
        if (form is null) return null;
        if (!IsValidPin(form["pin"]))
        {
            await page.DisplayAlertAsync("App Lock", "The PIN must be 4 to 6 digits.", "OK");
            return null;
        }
        if (form["pin"] != form["confirm"])
        {
            await page.DisplayAlertAsync("App Lock", "The two PINs do not match.", "OK");
            return null;
        }
        return form["pin"];
    }
}

/// <summary>Security actions shared by the business "More" page and the super admin Settings page.</summary>
public static class SecurityActions
{
    public static async Task SignOutEverywhereAsync(Page page, LaundryApiClient api, AppNavigator navigator)
    {
        if (!await page.DisplayAlertAsync("Sign out of all devices",
                "Use this if a phone with your account was lost or stolen. Every phone signed in with your account, including this one, " +
                "is signed out immediately. You then sign in again with your password.", "Sign Out Everywhere", "Cancel"))
            return;
        try
        {
            await api.LogoutAllDevicesAsync();
        }
        catch (Exception ex)
        {
            await page.DisplayAlertAsync("Sign out of all devices", ex.Message, "OK");
            return;
        }
        await page.DisplayAlertAsync("Signed out everywhere", "All sessions have ended. Sign in again with your password.", "OK");
        await navigator.SignOutAsync();
    }
}

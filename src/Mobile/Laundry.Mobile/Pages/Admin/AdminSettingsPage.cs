using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages.Admin;

/// <summary>Platform-owner account, database backups and sign-out.</summary>
public sealed class AdminSettingsPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;
    private readonly ApiConfig _config;
    private readonly Label _account = AdminUi.Body();
    private readonly Label _backupInfo = AdminUi.Small();
    private readonly VerticalStackLayout _backups = new() { Spacing = 4 };
    private readonly Button _backupButton = AdminUi.Secondary("Back Up Now");
    private readonly Label _twoStepStatus = AdminUi.Body();
    private readonly Button _twoStepButton = AdminUi.Primary("Turn On Two-Step Verification");
    private bool _twoStepOn;
    private readonly VerticalStackLayout _blocked = new() { Spacing = 8 };

    public AdminSettingsPage(LaundryApiClient api, SessionService session, AppNavigator navigator, ApiConfig config)
    {
        _api = api;
        _session = session;
        _navigator = navigator;
        _config = config;
        Title = "Settings";
        BackgroundColor = AdminUi.Page;

        var changePassword = AdminUi.Ghost("Change My Password");
        changePassword.Clicked += async (_, _) => await PasswordPrompt.ChangeAsync(this, _api, _session);
        _backupButton.Clicked += async (_, _) => await BackupAsync();
        _twoStepButton.Clicked += async (_, _) => await ToggleTwoStepAsync();
        var auditButton = AdminUi.Ghost("View Security Log");
        auditButton.Clicked += async (_, _) => await Shell.Current.GoToAsync($"{nameof(AuditLogPage)}?scope=platform");
        var appLock = AdminUi.Ghost("App Lock (PIN) on this phone");
        appLock.Clicked += async (_, _) => await AppLockService.ManageAsync(this, _session);
        var everywhere = AdminUi.Ghost("Sign Out of All Devices (lost phone)");
        everywhere.Clicked += async (_, _) => await SecurityActions.SignOutEverywhereAsync(this, _api, _navigator);
        var signOut = AdminUi.Danger("Sign Out");
        signOut.Clicked += async (_, _) => await _navigator.SignOutAsync();

        var (root, body) = AdminUi.Scaffold(LoadAsync);
        body.Add(AdminUi.Card(new VerticalStackLayout { Spacing = 6, Children = { AdminUi.H2("Platform owner account"), _account, changePassword, appLock, everywhere } }));
        body.Add(AdminUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                AdminUi.H2("Two-step verification"),
                AdminUi.Small("Strongly recommended. After your password, sign-in also asks for a 6-digit code from an authenticator app on your phone (Google Authenticator, Microsoft Authenticator or Authy). A stolen password alone is then useless."),
                _twoStepStatus, _twoStepButton
            }
        }));
        body.Add(AdminUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                AdminUi.H2("Barred devices"),
                AdminUi.Small("Devices and IP addresses barred from the owner area, e.g. after trying to register a second platform owner or guessing the setup key. Bars last 30 days. Tap to lift one."),
                _blocked
            }
        }));
        body.Add(AdminUi.Card(new VerticalStackLayout { Spacing = 6, Children = { AdminUi.H2("Security log"), AdminUi.Small("Admin sign-ins (including failed attempts), price changes, free access, suspensions and backups."), auditButton } }));
        body.Add(AdminUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                AdminUi.H2("Database backups"),
                AdminUi.Small("A backup runs automatically every night at 2:00 AM (14 kept). Copy them off the server regularly."),
                _backupInfo, _backups, _backupButton
            }
        }));
        body.Add(signOut);
        Content = root;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        var user = _session.Session?.User;
        _account.Text = $"{user?.FullName}\n{user?.Email}\nServer: {_config.BaseUrl}";
        try
        {
            _twoStepOn = (await _api.GetTotpStatusAsync()).Enabled;
            _twoStepStatus.Text = _twoStepOn ? "✅ On. Sign-in requires your authenticator code." : "⚠️ Off. Your account is protected by password only.";
            _twoStepStatus.TextColor = _twoStepOn ? AdminUi.Teal : AdminUi.Amber;
            _twoStepButton.Text = _twoStepOn ? "Turn Off Two-Step Verification" : "Turn On Two-Step Verification";

            var blocked = await _api.GetBlockedAsync();
            _blocked.Children.Clear();
            if (blocked.Count == 0) _blocked.Add(AdminUi.Small("None. No one has tried to get into the owner area."));
            foreach (var b in blocked)
                _blocked.Add(AdminUi.Row(b.Title, b.Subtitle, "Barred · tap to lift", AdminUi.Red, () => _ = LiftAsync(b)));

            var backups = await _api.GetBackupsAsync();
            _backupInfo.Text = backups.Files.Count == 0 ? $"No backups yet. Folder: {backups.Directory}" : $"{backups.Files.Count} backup(s) in {backups.Directory}";
            _backups.Children.Clear();
            foreach (var f in backups.Files.Take(5))
                _backups.Add(new VerticalStackLayout { Children = { AdminUi.Body(f.FileName), AdminUi.Small(f.Subtitle) } });
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) _backupInfo.Text = ex.Message;
        }
    }

    private async Task LiftAsync(BlockedClientDto b)
    {
        if (!await DisplayAlertAsync("Lift bar", $"{b.Title}\n\nAllow this device / IP to reach the owner area again?", "Lift Bar", "Cancel")) return;
        try
        {
            await _api.LiftBlockAsync(b.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }

    private async Task ToggleTwoStepAsync()
    {
        try
        {
            if (_twoStepOn)
            {
                var off = await FormPage.ShowAsync("Turn off two-step verification",
                    [new FormField("code", "Current 6-digit code from your authenticator app", Keyboard: Keyboard.Numeric)], "Turn Off");
                if (off is null) return;
                await _session.SaveAsync(await _api.DisableTotpAsync(off["code"]));
                await DisplayAlertAsync("Two-step verification", "Turned off.", "OK");
                await LoadAsync();
                return;
            }

            var setup = await _api.StartTotpSetupAsync();
            var grouped = string.Join(" ", Enumerable.Range(0, (setup.Secret.Length + 3) / 4)
                .Select(i => setup.Secret.Substring(i * 4, Math.Min(4, setup.Secret.Length - i * 4))));
            var action = await DisplayActionSheetAsync(
                $"1. Install Google Authenticator (or Microsoft Authenticator / Authy).\n2. Add an account using this setup key:\n\n{grouped}\n\n3. Then enter the 6-digit code it shows.",
                "Cancel", null, "Open authenticator app", "Copy setup key", "I've added it, enter code");
            if (action is null or "Cancel") return;
            if (action == "Open authenticator app")
            {
                if (!await Launcher.Default.TryOpenAsync(setup.OtpAuthUri))
                {
                    await Clipboard.Default.SetTextAsync(setup.Secret);
                    await DisplayAlertAsync("Authenticator", "No authenticator app found. The setup key was copied; install Google Authenticator and paste it.", "OK");
                }
            }
            else if (action == "Copy setup key")
            {
                await Clipboard.Default.SetTextAsync(setup.Secret);
                await DisplayAlertAsync("Copied", "Setup key copied. In your authenticator app choose 'Enter a setup key' and paste it.", "OK");
            }

            var form = await FormPage.ShowAsync("Confirm two-step verification",
                [new FormField("code", "6-digit code shown in your authenticator app", Keyboard: Keyboard.Numeric)], "Turn On",
                $"Setup key: {grouped}");
            if (form is null) return;
            await _session.SaveAsync(await _api.EnableTotpAsync(form["code"]));
            await DisplayAlertAsync("Two-step verification is on",
                "From now on, sign-in asks for a code from your authenticator app. Keep the setup key somewhere safe (e.g. written down) in case you lose your phone.", "OK");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Two-step verification", ex.Message, "OK");
        }
    }

    private async Task BackupAsync()
    {
        _backupButton.IsEnabled = false;
        _backupButton.Text = "Backing up…";
        try
        {
            var file = await _api.RunBackupAsync();
            await DisplayAlertAsync("Backup", $"Backup created: {file.FileName}", "OK");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Backup failed", ex.Message, "OK");
        }
        finally
        {
            _backupButton.IsEnabled = true;
            _backupButton.Text = "Back Up Now";
        }
    }
}

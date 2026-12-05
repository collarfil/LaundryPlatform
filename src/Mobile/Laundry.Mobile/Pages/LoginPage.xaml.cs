using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>
/// The one Login / Register page for every user. After login the server's answer decides the area:
/// super admin → platform dashboard; laundry owner/cashier → business workspace.
/// </summary>
public partial class LoginPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;
    private readonly ApiConfig _config;

    public LoginPage(LaundryApiClient api, SessionService session, AppNavigator navigator, ApiConfig config)
    {
        InitializeComponent();
        _api = api;
        _session = session;
        _navigator = navigator;
        _config = config;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        // Builds for testers/customers have the real server built in and it cannot be changed: otherwise someone
        // could point a phone at a fake server and collect passwords. Debug builds can still switch servers.
        ServerLabel.IsVisible = ApiConfig.CanChangeServer;
        ServerLabel.Text = $"Server: {_config.BaseUrl} (tap to change)";
    }

    private async void OnSignInClicked(object? sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        if (string.IsNullOrWhiteSpace(EmailEntry.Text) || string.IsNullOrEmpty(PasswordEntry.Text))
        {
            ShowError("Enter your email and password.");
            return;
        }

        SetBusy(true);
        try
        {
            var auth = await _api.LoginAsync(new LoginRequest(EmailEntry.Text.Trim(), PasswordEntry.Text,
                CodeEntry.IsVisible ? CodeEntry.Text : null));
            await _session.SaveAsync(auth);
            PasswordEntry.Text = CodeEntry.Text = string.Empty;
            CodeEntry.IsVisible = CodeCaption.IsVisible = false;
            await _navigator.GoHomeAsync(); // super admin → platform dashboard, others → business workspace
        }
        catch (ApiException ex) when (ex.Code == "TOTP_REQUIRED")
        {
            CodeEntry.IsVisible = CodeCaption.IsVisible = true;
            CodeEntry.Text = string.Empty;
            ShowError(ex.Message);
            CodeEntry.Focus();
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnRegisterClicked(object? sender, EventArgs e)
    {
        RegisterChoices.IsVisible = !RegisterChoices.IsVisible;
        RegisterButton.Text = RegisterChoices.IsVisible ? "Hide register options" : "Register";
    }

    private async void OnRegisterTenantClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(RegisterBusinessPage));

    /// <summary>
    /// Only one super admin may exist. If one already exists the user is told to register as a tenant,
    /// and the server flags the attempt (device + IP) in the security log.
    /// </summary>
    private async void OnRegisterSuperAdminClicked(object? sender, EventArgs e)
    {
        RegisterIntentDto intent;
        try
        {
            intent = await _api.RegisterSuperAdminIntentAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Register as Super Admin", ex.Message, "OK");
            return;
        }

        if (!intent.Allowed)
        {
            await DisplayAlertAsync("Super admin already exists",
                intent.Message ?? "A super admin already exists. You can only register as a tenant (laundry business).", "OK");
            return;
        }

        // If something is wrong, reopen the form with the name, email and key kept, so only the passwords are retyped.
        IReadOnlyDictionary<string, string>? previous = null;
        while (true)
        {
            var fields = new List<FormField>
            {
                new("name", "Your full name", Initial: previous?["name"]),
                new("email", "Email (used to log in)", Keyboard: Keyboard.Email, Initial: previous?["email"]),
                new("password", "Password (8+ characters, letters and numbers)", IsPassword: true),
                new("confirm", "Confirm password", IsPassword: true)
            };
            if (intent.SetupKeyRequired)
                fields.Add(new("key", "Setup key (needed once, only for this registration)",
                    "e.g. CW-XXXX-XXXX-XXXX", Initial: previous?.GetValueOrDefault("key")));

            var form = await FormPage.ShowAsync("Register as Super Admin", fields, "Register",
                "One-time setup for the platform owner. After this you log in with just your email and password. Careful: 3 wrong setup keys bar this device.");
            if (form is null) return;
            previous = form;

            if (form["password"] != form["confirm"])
            {
                await DisplayAlertAsync("Register as Super Admin", "The passwords do not match. Please type them again.", "OK");
                continue;
            }

            try
            {
                var auth = await _api.RegisterOwnerAsync(new OwnerRegisterRequest(form["name"], form["email"], form["password"],
                    form.TryGetValue("key", out var key) ? key : null));
                await _session.SaveAsync(auth);
                await DisplayAlertAsync("Welcome, Super Admin",
                    "Your platform account is ready. Next time, just log in with your email and password.\n\nNext: Settings → turn on two-step verification, then set the subscription price under Pricing.", "Open My Platform");
                await _navigator.GoHomeAsync();
                return;
            }
            catch (ApiException ex) when (ex.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Unauthorized)
            {
                await DisplayAlertAsync("Register as Super Admin", ex.Message, "Try again");
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Register as Super Admin", ex.Message, "OK");
                return;
            }
        }
    }

    private async void OnServerTapped(object? sender, TappedEventArgs e)
    {
        if (!ApiConfig.CanChangeServer) return;
        var url = await DisplayPromptAsync("API server", "Backend address (e.g. http://192.168.1.10:5285 for a real phone):",
            "Save", "Cancel", initialValue: _config.BaseUrl, keyboard: Keyboard.Url);
        if (url is null) return;
        _config.BaseUrl = url;
        ServerLabel.Text = $"Server: {_config.BaseUrl} (tap to change)";
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private void SetBusy(bool busy)
    {
        SignInButton.IsEnabled = !busy;
        Busy.IsVisible = Busy.IsRunning = busy;
    }
}

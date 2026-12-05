using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

public partial class MorePage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;

    public MorePage(LaundryApiClient api, SessionService session, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _session = session;
        _navigator = navigator;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        Render();
        try
        {
            _session.UpdateSession(await _api.GetSessionAsync());
            Render();
        }
        catch { /* keep cached view */ }
    }

    private void Render()
    {
        var s = _session.Session;
        BusinessLabel.Text = s?.Business?.Name ?? "Business";
        UserLabel.Text = s is null ? string.Empty : $"{s.User.FullName} · {Fmt.Status(s.User.Role)}";
        SubscriptionLabel.Text = $"Subscription: {s?.Subscription?.Summary ?? "—"}";
        AdminPanel.IsVisible = _session.IsBusinessAdmin;
        _ = RenderLockAsync();
    }

    private async void OnSettingsClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(nameof(BusinessSettingsPage));
    private async void OnPriceListClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(nameof(PriceListPage));
    private async void OnStaffClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(nameof(StaffPage));
    private async void OnExpensesClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(nameof(AccountingPage));
    private async void OnSecurityLogClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(nameof(AuditLogPage));
    private async void OnSubscriptionClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(AppNavigator.Subscription);

    private async void OnChangePasswordClicked(object? sender, EventArgs e) => await PasswordPrompt.ChangeAsync(this, _api, _session);

    private async void OnAppLockClicked(object? sender, EventArgs e)
    {
        await AppLockService.ManageAsync(this, _session);
        await RenderLockAsync();
    }

    private async Task RenderLockAsync() =>
        AppLockButton.Text = await AppLockService.IsEnabledAsync(_session.Session?.User.Id)
            ? $"App Lock (PIN): ON · {AppLockService.LockAfterLabel.ToLowerInvariant()}"
            : "App Lock (PIN): OFF · tap to turn on";

    private async void OnSignOutEverywhereClicked(object? sender, EventArgs e) =>
        await SecurityActions.SignOutEverywhereAsync(this, _api, _navigator);

    private async void OnSignOutClicked(object? sender, EventArgs e)
    {
        if (await DisplayAlertAsync("Sign out", "Sign out of this device?", "Sign Out", "Cancel"))
            await _navigator.SignOutAsync();
    }
}

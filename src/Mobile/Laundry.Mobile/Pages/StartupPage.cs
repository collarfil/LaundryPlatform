using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>Splash: restores the saved session, refreshes it from the server and routes by role.</summary>
public sealed class StartupPage : ContentPage
{
    private readonly SessionService _session;
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private bool _started;

    public StartupPage(SessionService session, LaundryApiClient api, AppNavigator navigator)
    {
        _session = session;
        _api = api;
        _navigator = navigator;
        BackgroundColor = Color.FromArgb("#173B57");
        Content = new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Spacing = 16,
            Children =
            {
                new Label { Text = "Clean Wash", FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center },
                new ActivityIndicator { IsRunning = true, Color = Color.FromArgb("#18A999") }
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_started) return;
        _started = true;

        SessionService.DeleteCachedDocuments(TimeSpan.FromDays(1));
        await _session.RestoreAsync();
        if (!_session.IsSignedIn)
        {
            var seen = Preferences.Default.Get("onboarding_seen", false);
            await Shell.Current.GoToAsync(seen ? AppNavigator.Login : AppNavigator.Onboarding);
            return;
        }

        try
        {
            // Subscription may have been paid, expired or suspended since last launch.
            _session.UpdateSession(await _api.GetSessionAsync());
        }
        catch (ApiException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            _session.Clear();
        }
        catch (ApiException)
        {
            // Offline: continue with the cached session; the server still enforces access on every call.
        }

        await _navigator.GoHomeAsync();
        await AppLockService.LockIfEnabledAsync(_session);
    }
}

using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>Full-screen PIN prompt. Cannot be dismissed with Back: unlock with the PIN or sign out.</summary>
public sealed class AppLockPage : ContentPage
{
    private readonly SessionService _session;
    private readonly TaskCompletionSource _unlocked = new();
    private readonly Entry _pin;
    private readonly Label _error;
    private readonly Button _unlock;

    public Task Unlocked => _unlocked.Task;

    public AppLockPage(SessionService session)
    {
        _session = session;
        BackgroundColor = Color.FromArgb("#173B57");
        Shell.SetNavBarIsVisible(this, false);

        _pin = new Entry
        {
            Placeholder = "PIN",
            IsPassword = true,
            Keyboard = Keyboard.Numeric,
            MaxLength = 6,
            FontSize = 28,
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Colors.White,
            PlaceholderColor = Color.FromArgb("#8FA6BA"),
            ReturnType = ReturnType.Done
        };
        _pin.Completed += async (_, _) => await UnlockAsync();
        _error = new Label { TextColor = Color.FromArgb("#FFB4A9"), FontSize = 14, HorizontalTextAlignment = TextAlignment.Center, IsVisible = false };
        _unlock = new Button { Text = "Unlock", BackgroundColor = Color.FromArgb("#18A999"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold, CornerRadius = 14, HeightRequest = 50 };
        _unlock.Clicked += async (_, _) => await UnlockAsync();
        var signOut = new Button { Text = "Forgot PIN? Sign out", BackgroundColor = Colors.Transparent, TextColor = Color.FromArgb("#C9D6E2") };
        signOut.Clicked += async (_, _) => await SignOutAsync("Sign out? You will need your email and password to sign in again.");

        var user = session.Session?.User;
        Content = new VerticalStackLayout
        {
            Padding = new Thickness(32, 0),
            Spacing = 14,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = "🔒", FontSize = 44, HorizontalOptions = LayoutOptions.Center },
                new Label { Text = "Clean Wash is locked", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center },
                new Label
                {
                    Text = user is null ? "Enter your PIN" : $"{user.FullName}, enter your PIN to continue",
                    FontSize = 14, TextColor = Color.FromArgb("#C9D6E2"), HorizontalTextAlignment = TextAlignment.Center
                },
                _pin, _error, _unlock, signOut
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Task.Delay(300);
        _pin.Focus();
    }

    protected override bool OnBackButtonPressed() => true; // the lock cannot be skipped

    private async Task UnlockAsync()
    {
        var pin = _pin.Text?.Trim() ?? string.Empty;
        if (pin.Length == 0) return;
        _unlock.IsEnabled = false;
        try
        {
            if (await AppLockService.VerifyAsync(pin))
            {
                _pin.Unfocus();
                await Navigation.PopModalAsync(false);
                _unlocked.TrySetResult();
                return;
            }

            var left = AppLockService.MaxFailures - AppLockService.Failures;
            if (left <= 0)
            {
                await SignOutAsync(null);
                return;
            }
            _error.Text = $"Wrong PIN. {left} attempt(s) left before you are signed out.";
            _error.IsVisible = true;
            _pin.Text = string.Empty;
            _pin.Focus();
        }
        finally
        {
            _unlock.IsEnabled = true;
        }
    }

    private async Task SignOutAsync(string? confirm)
    {
        if (confirm is not null && !await DisplayAlertAsync("Sign out", confirm, "Sign Out", "Cancel")) return;
        _session.Clear();
        if (confirm is null)
            await DisplayAlertAsync("Signed out", "Too many wrong PINs. Sign in again with your email and password.", "OK");
        await Navigation.PopModalAsync(false);
        _unlocked.TrySetResult();
        await Shell.Current.GoToAsync(AppNavigator.Login);
    }
}

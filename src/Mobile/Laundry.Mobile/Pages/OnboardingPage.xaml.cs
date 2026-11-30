using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

public partial class OnboardingPage : ContentPage
{

    public OnboardingPage()
    {
        InitializeComponent();
    }

    private async void OnGetStartedClicked(object? sender, EventArgs e)
    {
        Preferences.Default.Set("onboarding_seen", true);
        await Shell.Current.GoToAsync(AppNavigator.Login);
    }
}

using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

public partial class RegisterBusinessPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;

    public RegisterBusinessPage(LaundryApiClient api, SessionService session, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _session = session;
        _navigator = navigator;
    }

    private async void OnRegisterClicked(object? sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        string? error = null;
        if (string.IsNullOrWhiteSpace(BusinessNameEntry.Text) || string.IsNullOrWhiteSpace(OwnerNameEntry.Text)
            || string.IsNullOrWhiteSpace(PhoneEntry.Text) || string.IsNullOrWhiteSpace(EmailEntry.Text))
            error = "Fill in all the fields.";
        else if ((PasswordEntry.Text ?? "").Length < 8)
            error = "Password must be at least 8 characters.";
        else if (PasswordEntry.Text != ConfirmEntry.Text)
            error = "Passwords do not match.";

        if (error is not null)
        {
            ErrorLabel.Text = error;
            ErrorLabel.IsVisible = true;
            return;
        }

        RegisterButton.IsEnabled = false;
        Busy.IsVisible = Busy.IsRunning = true;
        try
        {
            var auth = await _api.RegisterBusinessAsync(new RegisterBusinessRequest(
                BusinessNameEntry.Text!.Trim(), OwnerNameEntry.Text!.Trim(), PhoneEntry.Text!.Trim(),
                EmailEntry.Text!.Trim(), PasswordEntry.Text!));
            await _session.SaveAsync(auth);
            await _navigator.GoHomeAsync(); // goes to the subscription payment screen
        }
        catch (Exception ex)
        {
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = true;
        }
        finally
        {
            RegisterButton.IsEnabled = true;
            Busy.IsVisible = Busy.IsRunning = false;
        }
    }
}

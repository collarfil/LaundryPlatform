using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

public partial class StaffPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;

    public StaffPage(LaundryApiClient api, SessionService session, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _session = session;
        _navigator = navigator;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try { StaffView.ItemsSource = await _api.GetStaffAsync(); }
        catch (Exception ex) { if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Error", ex.Message, "OK"); }
    }

    private async void OnAddClicked(object? sender, EventArgs e)
    {
        var form = await FormPage.ShowAsync("New Staff Member",
        [
            new FormField("name", "Full name", "e.g. Amaka Obi"),
            new FormField("email", "Email (used to sign in)", "e.g. amaka@mylaundry.ng", Keyboard.Email),
            new FormField("phone", "Phone number", "e.g. 0803 000 1122", Keyboard.Telephone, Required: false),
            new FormField("password", "Temporary password (8+ characters, letters and numbers)", IsPassword: true),
            new FormField("role", "Role", Options: ["Cashier / Attendant", "Business Admin (Manager)"])
        ], "Add Staff");
        if (form is null) return;

        try
        {
            await _api.CreateStaffAsync(new CreateStaffRequest(form["name"], form["email"],
                string.IsNullOrWhiteSpace(form["phone"]) ? null : form["phone"], form["password"],
                form["role"].StartsWith("Cashier") ? "Attendant" : "BusinessAdmin"));
            await DisplayAlertAsync("Staff added", $"{form["name"]} can now sign in with {form["email"]}.", "OK");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Could not add staff", ex.Message, "OK");
        }
    }

    private async void OnStaffSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not UserDto user) return;
        StaffView.SelectedItem = null;
        if (user.Id == _session.Session?.User.Id)
        {
            await DisplayAlertAsync(user.FullName, "This is your own account.", "OK");
            return;
        }

        var toggle = user.IsActive ? "Deactivate" : "Reactivate";
        var roleAction = user.Role == "Attendant" ? "Make Business Admin" : "Make Attendant";
        var action = await DisplayActionSheetAsync(user.FullName, "Close", null, toggle, roleAction, "Reset Password");
        if (action is null or "Close") return;

        var role = user.Role;
        var active = user.IsActive;
        string? newPassword = null;
        if (action == toggle) active = !active;
        else if (action == roleAction) role = user.Role == "Attendant" ? "BusinessAdmin" : "Attendant";
        else if (action == "Reset Password")
        {
            var form = await FormPage.ShowAsync($"Reset password for {user.FullName}",
                [new FormField("password", "New password (8+ characters, letters and numbers)", IsPassword: true)], "Reset Password");
            if (form is null) return;
            newPassword = form["password"];
        }

        try
        {
            await _api.UpdateStaffAsync(user.Id, new UpdateStaffRequest(user.FullName, user.PhoneNumber, role, active, newPassword));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Could not update", ex.Message, "OK");
        }
    }
}

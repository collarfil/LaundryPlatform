using System.Globalization;
using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

public partial class BusinessSettingsPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;

    public BusinessSettingsPage(LaundryApiClient api, SessionService session, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _session = session;
        _navigator = navigator;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            var b = await _api.GetBusinessAsync();
            NameEntry.Text = b.Name;
            OwnerEntry.Text = b.OwnerName;
            PhoneEntry.Text = b.PhoneNumber;
            AddressEntry.Text = b.Address;
            BranchEntry.Text = b.BranchName;
            VatSwitch.IsToggled = b.VatEnabled;
            VatRateEntry.Text = b.VatRatePercent.ToString("0.##", CultureInfo.InvariantCulture);
            PrefixEntry.Text = b.InvoicePrefix;
            MaxDiscountEntry.Text = b.MaxAttendantDiscountPercent.ToString("0.##", CultureInfo.InvariantCulture);
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) Show(ex.Message, true);
        }
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        if (!decimal.TryParse(VatRateEntry.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var rate))
        {
            Show("Enter a valid VAT rate, e.g. 7.5", true);
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            var updated = await _api.UpdateBusinessAsync(new UpdateBusinessRequest(
                NameEntry.Text ?? "", OwnerEntry.Text ?? "", PhoneEntry.Text ?? "", AddressEntry.Text, BranchEntry.Text,
                VatSwitch.IsToggled, rate, PrefixEntry.Text ?? "",
                decimal.TryParse(MaxDiscountEntry.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var maxDiscount) ? maxDiscount : null));
            if (_session.Session is { } s) _session.UpdateSession(s with { Business = updated });
            Show("Settings saved.", false);
        }
        catch (Exception ex)
        {
            Show(ex.Message, true);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private void Show(string text, bool error)
    {
        MessageLabel.Text = text;
        MessageLabel.TextColor = error ? Color.FromArgb("#C0392B") : Color.FromArgb("#118578");
        MessageLabel.IsVisible = true;
    }
}

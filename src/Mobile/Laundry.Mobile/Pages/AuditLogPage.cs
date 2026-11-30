using Laundry.Mobile.Models;
using Laundry.Mobile.Pages.Admin;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>Read-only security log: who did what sensitive action and when (for the business admin or the platform owner).</summary>
public sealed class AuditLogPage : ContentPage, IQueryAttributable
{
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private readonly VerticalStackLayout _list = new() { Spacing = 8 };
    private bool _platform;

    public AuditLogPage(LaundryApiClient api, AppNavigator navigator)
    {
        _api = api;
        _navigator = navigator;
        Title = "Security Log";
        BackgroundColor = AdminUi.Page;
        var (root, body) = AdminUi.Scaffold(LoadAsync);
        body.Add(AdminUi.Small("Sign-ins, failed attempts, lockouts, staff and price changes, discounts, cancellations and other sensitive actions. Records cannot be edited or deleted."));
        body.Add(_list);
        Content = root;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query) =>
        _platform = query.TryGetValue("scope", out var v) && v as string == "platform";

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var events = _platform ? await _api.GetPlatformAuditAsync() : await _api.GetBusinessAuditAsync();
            _list.Children.Clear();
            if (events.Count == 0) _list.Add(AdminUi.Small("Nothing recorded yet."));
            foreach (var e in events)
            {
                var warn = e.Action.Contains("failed") || e.Action.Contains("locked") || e.Action.Contains("cancelled") || e.Action.Contains("deleted");
                _list.Add(AdminUi.Row(e.Title, e.Subtitle, warn ? "Review" : null, AdminUi.Amber));
            }
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }
}

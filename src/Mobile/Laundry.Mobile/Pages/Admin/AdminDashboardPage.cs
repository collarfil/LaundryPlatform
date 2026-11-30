using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages.Admin;

/// <summary>Platform overview: tenants, revenue, renewals due and recent subscription payments.</summary>
public sealed class AdminDashboardPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private readonly VerticalStackLayout _body;
    private readonly (Border Tile, Label Value, Label Note) _total, _active, _pending, _revenue;
    private readonly VerticalStackLayout _expiring = new() { Spacing = 8 };
    private readonly VerticalStackLayout _payments = new() { Spacing = 8 };

    public AdminDashboardPage(LaundryApiClient api, AppNavigator navigator)
    {
        _api = api;
        _navigator = navigator;
        Title = "Platform Dashboard";
        BackgroundColor = AdminUi.Page;

        _total = AdminUi.Stat("Laundry businesses");
        _active = AdminUi.Stat("Active", AdminUi.Teal);
        _pending = AdminUi.Stat("Awaiting payment / Suspended", AdminUi.Amber);
        _revenue = AdminUi.Stat("Subscription revenue", AdminUi.Teal);

        var grid = new Grid { ColumnDefinitions = { new(), new() }, RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) }, ColumnSpacing = 10, RowSpacing = 10 };
        grid.Add(_total.Tile, 0, 0);
        grid.Add(_active.Tile, 1, 0);
        grid.Add(_pending.Tile, 0, 1);
        grid.Add(_revenue.Tile, 1, 1);

        var (root, body) = AdminUi.Scaffold(LoadAsync);
        _body = body;
        body.Add(grid);
        body.Add(AdminUi.H2("Renewals due in the next 30 days"));
        body.Add(_expiring);
        body.Add(AdminUi.H2("Recent subscription payments"));
        body.Add(_payments);
        Content = root;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var o = await _api.GetAdminOverviewAsync();
            _total.Value.Text = o.TotalBusinesses.ToString();
            _total.Note.Text = $"{o.Businesses.Count(b => b.IsComplimentary)} on free (complimentary) access";
            _active.Value.Text = o.ActiveBusinesses.ToString();
            _active.Note.Text = "paid or complimentary";
            _pending.Value.Text = $"{o.PendingBusinesses} / {o.SuspendedBusinesses}";
            _revenue.Value.Text = Fmt.Money(o.TotalRevenueCollected, o.Currency);
            _revenue.Note.Text = $"{o.VerifiedPaymentsCount} verified payment(s)";

            _expiring.Children.Clear();
            var due = o.Businesses
                .Where(b => b is { HasActiveAccess: true, IsComplimentary: false, SubscriptionEndsUtc: not null }
                            && b.SubscriptionEndsUtc <= DateTimeOffset.UtcNow.AddDays(30))
                .OrderBy(b => b.SubscriptionEndsUtc).ToList();
            if (due.Count == 0) _expiring.Add(AdminUi.Small("None."));
            foreach (var b in due)
                _expiring.Add(AdminUi.Row(b.Name, $"{b.OwnerName} · {b.PhoneNumber}", $"Ends {Fmt.DateOnly(b.SubscriptionEndsUtc!.Value)}", AdminUi.Amber));

            _payments.Children.Clear();
            if (o.RecentPayments.Count == 0) _payments.Add(AdminUi.Small("No subscription payments yet."));
            foreach (var p in o.RecentPayments.Take(15))
                _payments.Add(AdminUi.Row(p.Title, p.Subtitle + (p.PromoCode is null ? "" : $" · promo {p.PromoCode} (-{Fmt.Money(p.DiscountAmount)})")));
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }
}

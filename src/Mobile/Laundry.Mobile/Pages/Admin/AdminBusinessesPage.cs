using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages.Admin;

/// <summary>All laundry businesses: search, filter, free access, suspend and reactivate.</summary>
public sealed class AdminBusinessesPage : ContentPage
{
    private static readonly string[] Filters = ["All", "Active (paid)", "Free (complimentary)", "Awaiting payment", "Expired", "Suspended"];

    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private readonly SearchBar _search;
    private readonly Picker _filter;
    private readonly VerticalStackLayout _list = new() { Spacing = 8 };
    private readonly Label _count = AdminUi.Small();
    private List<BusinessSummaryDto> _all = [];

    public AdminBusinessesPage(LaundryApiClient api, AppNavigator navigator)
    {
        _api = api;
        _navigator = navigator;
        Title = "Businesses";
        BackgroundColor = AdminUi.Page;

        _search = new SearchBar { Placeholder = "Search name, owner, phone or email", BackgroundColor = Colors.White, TextColor = AdminUi.Navy };
        _search.TextChanged += (_, _) => Render();
        _filter = new Picker { ItemsSource = Filters, SelectedIndex = 0, TextColor = AdminUi.Navy };
        _filter.SelectedIndexChanged += (_, _) => Render();

        var (root, body) = AdminUi.Scaffold(LoadAsync);
        body.Add(_search);
        body.Add(_filter);
        body.Add(AdminUi.Small("Tap a business to give or remove free access, or to suspend / reactivate it."));
        body.Add(_count);
        body.Add(_list);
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
            _all = (await _api.GetAdminOverviewAsync()).Businesses.ToList();
            Render();
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }

    private void Render()
    {
        var q = _search.Text?.Trim() ?? "";
        IEnumerable<BusinessSummaryDto> items = _all;
        if (q.Length > 0)
            items = items.Where(b => $"{b.Name} {b.OwnerName} {b.PhoneNumber} {b.Email}".Contains(q, StringComparison.OrdinalIgnoreCase));
        items = _filter.SelectedIndex switch
        {
            1 => items.Where(b => b.HasActiveAccess && !b.IsComplimentary && b.Status != "Suspended"),
            2 => items.Where(b => b.IsComplimentary),
            3 => items.Where(b => b.Status == "PendingSubscription"),
            4 => items.Where(b => b.Status == "SubscriptionExpired"),
            5 => items.Where(b => b.Status == "Suspended"),
            _ => items
        };

        var list = items.ToList();
        _count.Text = $"{list.Count} business(es)";
        _list.Children.Clear();
        foreach (var b in list)
            _list.Add(AdminUi.Row(b.Name, $"{b.Subtitle}\n{b.Email} · joined {Fmt.DateOnly(b.CreatedAtUtc)}", b.StatusDisplay, b.StatusColor,
                () => _ = ManageAsync(b)));
    }

    private async Task ManageAsync(BusinessSummaryDto b)
    {
        var freeAction = b.IsComplimentary ? "Remove free access (must pay)" : "Give free access (complimentary, never expires)";
        var suspendAction = b.Status == "Suspended" ? "Reactivate" : "Suspend";
        var action = await DisplayActionSheetAsync(b.Name, "Close", null, freeAction, suspendAction);
        try
        {
            if (action == freeAction)
            {
                var grant = !b.IsComplimentary;
                var question = grant
                    ? $"{b.Name} will have full access for free and will never be asked to pay. Use this for your own laundry."
                    : $"{b.Name} will need to pay the annual subscription to keep using the app.";
                if (!await DisplayAlertAsync(grant ? "Give free access" : "Remove free access", question, "Confirm", "Cancel")) return;
                await _api.SetComplimentaryAsync(b.Id, grant);
            }
            else if (action == "Suspend")
            {
                var form = await FormPage.ShowAsync($"Suspend {b.Name}",
                    [new FormField("reason", "Reason (shown to the business)", "e.g. Fraudulent activity")], "Suspend Business");
                if (form is null) return;
                await _api.SuspendBusinessAsync(b.Id, form["reason"]);
            }
            else if (action == "Reactivate")
            {
                await _api.ReactivateBusinessAsync(b.Id);
            }
            else return;

            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }
}

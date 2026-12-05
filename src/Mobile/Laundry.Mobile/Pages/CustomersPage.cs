using Laundry.Mobile.Models;
using Laundry.Mobile.Pages.Admin;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>
/// Customer directory: search by name or phone, add customers, and a "Owing money" view of every debtor
/// with one-tap WhatsApp payment reminders.
/// </summary>
public sealed class CustomersPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;

    private readonly SearchBar _search;
    private readonly Button _allTab;
    private readonly Button _owingTab;
    private readonly Label _summary = AdminUi.Small();
    private readonly VerticalStackLayout _list = new() { Spacing = 8 };
    private bool _showOwing;
    private CancellationTokenSource? _typing;

    public CustomersPage(LaundryApiClient api, SessionService session, AppNavigator navigator)
    {
        _api = api;
        _session = session;
        _navigator = navigator;
        Title = "Customers";
        BackgroundColor = AdminUi.Page;

        _search = new SearchBar { Placeholder = "Search name or phone number", TextColor = AdminUi.Navy, BackgroundColor = Colors.White };
        _search.SearchButtonPressed += async (_, _) => await LoadAsync();
        _search.TextChanged += async (_, _) =>
        {
            // Search as you type, after a short pause.
            _typing?.Cancel();
            _typing = new CancellationTokenSource();
            var token = _typing.Token;
            try { await Task.Delay(400, token); } catch (TaskCanceledException) { return; }
            await LoadAsync();
        };

        _allTab = Tab("All Customers");
        _owingTab = Tab("Owing Money");
        _allTab.Clicked += async (_, _) => { _showOwing = false; await LoadAsync(); };
        _owingTab.Clicked += async (_, _) => { _showOwing = true; await LoadAsync(); };
        var tabs = new Grid { ColumnDefinitions = { new(), new() }, ColumnSpacing = 6 };
        tabs.Add(_allTab, 0);
        tabs.Add(_owingTab, 1);

        var add = AdminUi.Primary("+ New Customer");
        add.Clicked += async (_, _) => await AddAsync();

        var (root, body) = AdminUi.Scaffold(LoadAsync);
        body.Add(_search);
        body.Add(tabs);
        body.Add(add);
        body.Add(_summary);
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
        StyleTab(_allTab, !_showOwing);
        StyleTab(_owingTab, _showOwing);
        _search.IsVisible = !_showOwing;
        try
        {
            _list.Children.Clear();
            if (_showOwing) await LoadDebtorsAsync();
            else await LoadCustomersAsync();
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) _summary.Text = ex.Message;
        }
    }

    private async Task LoadCustomersAsync()
    {
        var customers = await _api.SearchCustomersAsync(_search.Text);
        _summary.Text = string.IsNullOrWhiteSpace(_search.Text)
            ? $"{customers.Count} customer(s) shown, A–Z. Search to find anyone else."
            : $"{customers.Count} match(es) for \"{_search.Text.Trim()}\".";
        if (customers.Count == 0) _list.Add(AdminUi.Small("No customers found. Tap + New Customer to add one."));
        foreach (var c in customers)
        {
            var id = c.Id;
            _list.Add(AdminUi.Row(c.FullName, $"{c.PhoneNumber}{(string.IsNullOrWhiteSpace(c.Address) ? "" : " · " + c.Address)}",
                null, null, () => _ = OpenAsync(id)));
        }
    }

    private async Task LoadDebtorsAsync()
    {
        var debtors = await _api.GetDebtorsAsync();
        var total = debtors.Sum(d => d.Outstanding);
        _summary.Text = debtors.Count == 0
            ? "Nobody owes you money. 🎉"
            : $"{debtors.Count} customer(s) owe a total of {Fmt.Money(total, _session.Currency)}. Tap one to send a reminder.";
        foreach (var d in debtors)
        {
            var debtor = d;
            var days = (int)(DateTimeOffset.UtcNow - d.OldestInvoiceAtUtc).TotalDays;
            _list.Add(AdminUi.Row(d.FullName,
                $"{d.PhoneNumber} · {d.InvoicesOwing} invoice(s) · oldest {days} day(s) ago",
                Fmt.Money(d.Outstanding, _session.Currency), days > 30 ? AdminUi.Red : AdminUi.Amber,
                () => _ = DebtorActionsAsync(debtor)));
        }
    }

    private async Task DebtorActionsAsync(DebtorDto d)
    {
        var choice = await DisplayActionSheetAsync($"{d.FullName} owes {Fmt.Money(d.Outstanding, _session.Currency)}", "Close", null,
            "Send WhatsApp Reminder", "Call", "Open Customer Profile");
        switch (choice)
        {
            case "Send WhatsApp Reminder":
                await CustomerMessages.SendAsync(this, d.PhoneNumber, CustomerMessages.DebtReminder(d, _session));
                break;
            case "Call":
                CustomerDetailPage.Call(d.PhoneNumber);
                break;
            case "Open Customer Profile":
                await OpenAsync(d.CustomerId);
                break;
        }
    }

    private static Task OpenAsync(Guid id) => Shell.Current.GoToAsync($"{nameof(CustomerDetailPage)}?id={id}");

    private async Task AddAsync()
    {
        var form = await FormPage.ShowAsync("New Customer", CustomerDetailPage.Fields(null), "Save Customer");
        if (form is null) return;
        try
        {
            var created = await _api.CreateCustomerAsync(CustomerDetailPage.ToRequest(form));
            await OpenAsync(created.Id);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("New customer", ex.Message, "OK");
        }
    }

    private static Button Tab(string text) => new() { Text = text, CornerRadius = 12, HeightRequest = 44, FontAttributes = FontAttributes.Bold, BorderWidth = 1 };

    private static void StyleTab(Button tab, bool selected)
    {
        tab.BackgroundColor = selected ? AdminUi.Navy : Colors.White;
        tab.TextColor = selected ? Colors.White : AdminUi.Navy;
        tab.BorderColor = AdminUi.Navy;
    }
}

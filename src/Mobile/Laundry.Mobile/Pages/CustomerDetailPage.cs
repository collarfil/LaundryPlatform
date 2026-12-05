using Laundry.Mobile.Models;
using Laundry.Mobile.Pages.Admin;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>
/// One customer: contact details, lifetime figures (orders, spent, paid, owing, last visit),
/// order history, and quick actions (call, WhatsApp, payment reminder, edit).
/// </summary>
[QueryProperty(nameof(CustomerId), "id")]
public sealed class CustomerDetailPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;

    private readonly Label _name = AdminUi.H1();
    private readonly Label _contact = AdminUi.Body();
    private readonly Label _extra = AdminUi.Small();
    private readonly (Border Tile, Label Value, Label Note) _orders = AdminUi.Stat("Orders");
    private readonly (Border Tile, Label Value, Label Note) _spent = AdminUi.Stat("Total spent");
    private readonly (Border Tile, Label Value, Label Note) _owing = AdminUi.Stat("Owing", AdminUi.Amber);
    private readonly (Border Tile, Label Value, Label Note) _last = AdminUi.Stat("Last visit");
    private readonly Button _remind = AdminUi.Ghost("Send Payment Reminder");
    private readonly VerticalStackLayout _history = new() { Spacing = 8 };

    private CustomerDto? _customer;
    private List<InvoiceSummaryDto> _invoices = [];

    public string? CustomerId { get; set; }

    public CustomerDetailPage(LaundryApiClient api, SessionService session, AppNavigator navigator)
    {
        _api = api;
        _session = session;
        _navigator = navigator;
        Title = "Customer";
        BackgroundColor = AdminUi.Page;

        var call = AdminUi.Secondary("Call");
        call.Clicked += (_, _) => { if (_customer is not null) Call(_customer.PhoneNumber); };
        var chat = new Button { Text = "WhatsApp", BackgroundColor = Color.FromArgb("#25D366"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold, CornerRadius = 14, HeightRequest = 44 };
        chat.Clicked += async (_, _) =>
        {
            if (_customer is null) return;
            var first = _customer.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? _customer.FullName;
            await CustomerMessages.SendAsync(this, _customer.PhoneNumber, $"Hello {first}, ");
        };
        var edit = AdminUi.Ghost("Edit Details");
        edit.Clicked += async (_, _) => await EditAsync();
        _remind.Clicked += async (_, _) => await RemindAsync();

        var actions = new Grid { ColumnDefinitions = { new(), new() }, ColumnSpacing = 8 };
        actions.Add(call, 0);
        actions.Add(chat, 1);

        var stats = new Grid { ColumnDefinitions = { new(), new() }, RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) }, ColumnSpacing = 10, RowSpacing = 10 };
        stats.Add(_orders.Tile, 0, 0);
        stats.Add(_spent.Tile, 1, 0);
        stats.Add(_owing.Tile, 0, 1);
        stats.Add(_last.Tile, 1, 1);

        var (root, body) = AdminUi.Scaffold(LoadAsync);
        body.Add(AdminUi.Card(new VerticalStackLayout { Spacing = 4, Children = { _name, _contact, _extra } }));
        body.Add(actions);
        body.Add(stats);
        body.Add(_remind);
        body.Add(edit);
        body.Add(AdminUi.H2("Order history"));
        body.Add(_history);
        Content = root;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (!Guid.TryParse(CustomerId, out var id)) return;
        try
        {
            var customerTask = _api.GetCustomerAsync(id);
            var invoicesTask = _api.GetCustomerInvoicesAsync(id);
            _customer = await customerTask;
            _invoices = await invoicesTask;
            Render();
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Customer", ex.Message, "OK");
        }
    }

    private void Render()
    {
        if (_customer is null) return;
        var c = _customer;
        var currency = _session.Currency;
        Title = c.FullName;
        _name.Text = c.FullName;
        _contact.Text = c.PhoneNumber + (string.IsNullOrWhiteSpace(c.Email) ? "" : $" · {c.Email}");
        var extra = new List<string>();
        if (!string.IsNullOrWhiteSpace(c.Address)) extra.Add(c.Address!);
        if (!string.IsNullOrWhiteSpace(c.Notes)) extra.Add($"Note: {c.Notes}");
        extra.Add($"Customer since {Fmt.DateOnly(c.CreatedAtUtc)}");
        _extra.Text = string.Join("\n", extra);

        var live = _invoices.Where(i => i.Status != "Cancelled").ToList();
        var owing = live.Sum(i => i.BalanceDue);
        _orders.Value.Text = live.Count.ToString();
        _orders.Note.Text = $"{live.Sum(i => i.ItemCount)} item line(s)";
        _spent.Value.Text = Fmt.Money(live.Sum(i => i.GrandTotal), currency);
        _spent.Note.Text = $"paid {Fmt.Money(live.Sum(i => i.AmountPaid), currency)}";
        _owing.Value.Text = Fmt.Money(owing, currency);
        _owing.Value.TextColor = owing > 0 ? AdminUi.Amber : AdminUi.Teal;
        _owing.Note.Text = owing > 0 ? $"on {live.Count(i => i.BalanceDue > 0)} invoice(s)" : "nothing owed";
        _last.Value.Text = live.Count == 0 ? "—" : Fmt.DateOnly(live.Max(i => i.CreatedAtUtc));
        _last.Note.Text = live.Count == 0 ? "no orders yet" : $"{(int)(DateTimeOffset.UtcNow - live.Max(i => i.CreatedAtUtc)).TotalDays} day(s) ago";
        _remind.IsVisible = owing > 0;

        _history.Children.Clear();
        if (_invoices.Count == 0) _history.Add(AdminUi.Small("No orders yet."));
        foreach (var i in _invoices)
        {
            var invoiceId = i.Id;
            _history.Add(AdminUi.Row($"{i.InvoiceNumber} · {i.StatusDisplay}", i.Subtitle, i.MoneyDisplay, i.MoneyColor,
                () => _ = Shell.Current.GoToAsync($"{nameof(InvoiceDetailPage)}?id={invoiceId}")));
        }
    }

    private async Task RemindAsync()
    {
        if (_customer is null) return;
        var owing = _invoices.Where(i => i.Status != "Cancelled" && i.BalanceDue > 0).ToList();
        if (owing.Count == 0) return;
        var debtor = new DebtorDto(_customer.Id, _customer.FullName, _customer.PhoneNumber, owing.Sum(i => i.BalanceDue), owing.Count, owing.Min(i => i.CreatedAtUtc));
        await CustomerMessages.SendAsync(this, _customer.PhoneNumber, CustomerMessages.DebtReminder(debtor, _session));
    }

    private async Task EditAsync()
    {
        if (_customer is null) return;
        var form = await FormPage.ShowAsync("Edit Customer", Fields(_customer), "Save Changes");
        if (form is null) return;
        try
        {
            _customer = await _api.UpdateCustomerAsync(_customer.Id, ToRequest(form));
            Render();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Edit customer", ex.Message, "OK");
        }
    }

    // ---- Shared with CustomersPage ----

    public static IReadOnlyList<FormField> Fields(CustomerDto? c) =>
    [
        new("name", "Full name", "e.g. Chioma Eze", Initial: c?.FullName),
        new("phone", "Phone number (used for WhatsApp)", "e.g. 0803 123 4567", Keyboard.Telephone, c?.PhoneNumber),
        new("email", "Email", "e.g. chioma@example.com", Keyboard.Email, c?.Email, Required: false),
        new("address", "Address / area", "e.g. 12 Allen Avenue, Ikeja", Initial: c?.Address, Required: false),
        new("notes", "Notes (preferences, allergies to detergents…)", Initial: c?.Notes, Required: false)
    ];

    public static UpsertCustomerRequest ToRequest(IReadOnlyDictionary<string, string> form) =>
        new(form["name"], form["phone"], NullIfEmpty(form["email"]), NullIfEmpty(form["address"]), NullIfEmpty(form["notes"]));

    private static string? NullIfEmpty(string v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    public static void Call(string phone)
    {
        try { PhoneDialer.Default.Open(phone); }
        catch { /* no dialer (e.g. tablet without SIM) */ }
    }
}

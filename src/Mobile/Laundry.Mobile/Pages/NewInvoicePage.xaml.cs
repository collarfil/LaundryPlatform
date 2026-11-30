using System.Collections.ObjectModel;
using System.Globalization;
using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>An item on the invoice being built (before it is saved).</summary>
public sealed class DraftLine
{
    public required Guid GarmentId { get; init; }
    public required string GarmentName { get; init; }
    public required Guid ServiceId { get; init; }
    public required string ServiceName { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal UnitPrice { get; init; }

    public decimal LineTotal => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);
    public string Description => $"{GarmentName} – {ServiceName}";
    public string QtyPrice => $"{Quantity:0.##} × {Fmt.Money(UnitPrice)}";
    public string TotalDisplay => Fmt.Money(LineTotal);
}

public partial class NewInvoicePage : ContentPage
{
    private static readonly string[] Methods = ["Cash", "BankTransfer", "Pos", "Other"];

    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private readonly SessionService _session;
    private CatalogDto? _catalog;
    private CustomerDto? _customer;
    private DraftLine? _editing;
    private CancellationTokenSource? _searchCts;

    public ObservableCollection<DraftLine> Lines { get; } = [];

    public NewInvoicePage(LaundryApiClient api, AppNavigator navigator, SessionService session)
    {
        InitializeComponent();
        _api = api;
        _navigator = navigator;
        _session = session;
        BindingContext = this;
        MethodPicker.ItemsSource = Methods.Select(Fmt.Status).ToList();
        MethodPicker.SelectedIndex = 0;
        DiscountTypePicker.ItemsSource = new List<string> { "₦", "%" };
        DiscountTypePicker.SelectedIndex = 0;
        Recalculate();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadCatalogAsync();
    }

    private async Task LoadCatalogAsync()
    {
        try
        {
            var selectedGarment = (GarmentPicker.SelectedItem as NamedItemDto)?.Id;
            var selectedService = (ServicePicker.SelectedItem as NamedItemDto)?.Id;

            _catalog = await _api.GetCatalogAsync();
            GarmentPicker.ItemsSource = _catalog.Garments.ToList();
            ServicePicker.ItemsSource = _catalog.Services.ToList();
            GarmentPicker.SelectedIndex = Math.Max(0, _catalog.Garments.ToList().FindIndex(g => g.Id == selectedGarment));
            ServicePicker.SelectedIndex = Math.Max(0, _catalog.Services.ToList().FindIndex(s => s.Id == selectedService));
            UpdateUnitPrice();
            Recalculate();

            // Prices are never pre-loaded: until the business admin sets them up, invoicing is not possible.
            var empty = _catalog.Prices.Count == 0;
            EmptyCatalogPanel.IsVisible = empty;
            ItemEditorCard.IsVisible = !empty;
            SetUpPricesButton.IsVisible = _session.IsBusinessAdmin;
            EmptyCatalogMessage.Text = _session.IsBusinessAdmin
                ? "Add the garments you accept, your service types and their prices before raising invoices."
                : "Your business admin has not added items and prices yet. Please ask them to set up the price list.";
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex))
                ShowError($"Could not load price list: {ex.Message}");
        }
    }

    private async void OnSetUpPricesClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync(nameof(PriceListPage));

    // ---------- Customer ----------
    private async void OnCustomerSearchChanged(object? sender, TextChangedEventArgs e)
    {
        var text = e.NewTextValue?.Trim() ?? string.Empty;
        _searchCts?.Cancel();
        if (text.Length < 2)
        {
            CustomerResultsView.IsVisible = false;
            return;
        }

        var cts = _searchCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(300, cts.Token); // debounce typing
            var results = await _api.SearchCustomersAsync(text);
            if (cts.IsCancellationRequested) return;
            CustomerResultsView.ItemsSource = results;
            CustomerResultsView.IsVisible = results.Count > 0;
        }
        catch (TaskCanceledException) { }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    private void OnCustomerSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is CustomerDto c)
            SetCustomer(c);
        CustomerResultsView.SelectedItem = null;
    }

    private async void OnNewCustomerClicked(object? sender, EventArgs e)
    {
        var form = await FormPage.ShowAsync("New Customer",
        [
            new FormField("name", "Full name", "e.g. John Adebayo"),
            new FormField("phone", "Phone number", "e.g. 0803 000 1122", Keyboard.Telephone),
            new FormField("email", "Email", "e.g. john@example.com", Keyboard.Email, Required: false),
            new FormField("address", "Address", "e.g. 12 Allen Avenue, Ikeja", Required: false)
        ], "Save Customer");
        if (form is null) return;

        var phone = form["phone"];
        try
        {
            SetCustomer(await _api.CreateCustomerAsync(new UpsertCustomerRequest(form["name"], phone,
                string.IsNullOrWhiteSpace(form["email"]) ? null : form["email"],
                string.IsNullOrWhiteSpace(form["address"]) ? null : form["address"])));
        }
        catch (ApiException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            // Phone already registered: offer to use the existing customer.
            var existing = (await _api.SearchCustomersAsync(phone)).FirstOrDefault();
            if (existing is not null && await DisplayAlertAsync("Customer exists", $"{ex.Message}\nUse {existing.FullName}?", "Use", "Cancel"))
                SetCustomer(existing);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Could not save customer", ex.Message, "OK");
        }
    }

    private void OnChangeCustomerClicked(object? sender, EventArgs e)
    {
        _customer = null;
        SelectedCustomerPanel.IsVisible = false;
        CustomerSearchPanel.IsVisible = true;
        CustomerSearchEntry.Text = string.Empty;
        CustomerSearchEntry.Focus();
    }

    private void SetCustomer(CustomerDto customer)
    {
        _customer = customer;
        SelectedCustomerName.Text = customer.FullName;
        SelectedCustomerPhone.Text = customer.PhoneNumber;
        SelectedCustomerPanel.IsVisible = true;
        CustomerSearchPanel.IsVisible = false;
        CustomerResultsView.IsVisible = false;
        ErrorLabel.IsVisible = false;
    }

    // ---------- Item editor ----------
    private void OnSelectionChanged(object? sender, EventArgs e) => UpdateUnitPrice();
    private void OnQtyChanged(object? sender, TextChangedEventArgs e) => UpdateUnitPrice();
    private void OnQtyMinusClicked(object? sender, EventArgs e) => QtyEntry.Text = Math.Max(1m, ParseQty() - 1m).ToString("0.##", CultureInfo.InvariantCulture);
    private void OnQtyPlusClicked(object? sender, EventArgs e) => QtyEntry.Text = (Math.Max(0m, ParseQty()) + 1m).ToString("0.##", CultureInfo.InvariantCulture);

    private decimal? CurrentUnitPrice()
    {
        if (_catalog is null || GarmentPicker.SelectedItem is not NamedItemDto g || ServicePicker.SelectedItem is not NamedItemDto s)
            return null;
        return _catalog.Prices.FirstOrDefault(p => p.GarmentItemId == g.Id && p.ServiceTypeId == s.Id)?.UnitPrice;
    }

    private void UpdateUnitPrice()
    {
        var price = CurrentUnitPrice();
        UnitPriceLabel.Text = price is null ? "No price" : Fmt.Money(price.Value);
        var qty = ParseQty();
        LinePreviewLabel.Text = price is null
            ? "This combination has no price yet. Ask your admin to set it in More › Price List."
            : qty > 0 ? $"Line total: {Fmt.Money(decimal.Round(qty * price.Value, 2))}" : "Enter a quantity.";
        AddItemButton.IsEnabled = price is not null && qty > 0;
    }

    private void OnAddItemClicked(object? sender, EventArgs e)
    {
        if (GarmentPicker.SelectedItem is not NamedItemDto g || ServicePicker.SelectedItem is not NamedItemDto s) return;
        var price = CurrentUnitPrice();
        var qty = ParseQty();
        if (price is null || qty <= 0) return;

        if (_editing is not null)
        {
            Lines[Lines.IndexOf(_editing)] = NewLine(g, s, qty, price.Value);
            EndEdit();
        }
        else if (Lines.FirstOrDefault(l => l.GarmentId == g.Id && l.ServiceId == s.Id) is { } same)
        {
            // Same garment + service again: just increase the quantity.
            Lines[Lines.IndexOf(same)] = NewLine(g, s, same.Quantity + qty, price.Value);
        }
        else
        {
            Lines.Add(NewLine(g, s, qty, price.Value));
        }

        QtyEntry.Text = "1";
        Recalculate();
    }

    private static DraftLine NewLine(NamedItemDto g, NamedItemDto s, decimal qty, decimal price) => new()
    {
        GarmentId = g.Id, GarmentName = g.Name, ServiceId = s.Id, ServiceName = s.Name, Quantity = qty, UnitPrice = price
    };

    private void OnEditLineTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is not DraftLine line || _catalog is null) return;
        _editing = line;
        GarmentPicker.SelectedIndex = _catalog.Garments.ToList().FindIndex(x => x.Id == line.GarmentId);
        ServicePicker.SelectedIndex = _catalog.Services.ToList().FindIndex(x => x.Id == line.ServiceId);
        QtyEntry.Text = line.Quantity.ToString("0.##", CultureInfo.InvariantCulture);
        ItemEditorTitle.Text = $"Edit: {line.Description}";
        AddItemButton.Text = "Update Item";
        CancelEditButton.IsVisible = true;
    }

    private void OnCancelEditClicked(object? sender, EventArgs e) => EndEdit();

    private void EndEdit()
    {
        _editing = null;
        ItemEditorTitle.Text = "2. Add Item";
        AddItemButton.Text = "Add Item";
        CancelEditButton.IsVisible = false;
        QtyEntry.Text = "1";
    }

    private void OnRemoveLineTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is DraftLine line)
        {
            if (_editing == line) EndEdit();
            Lines.Remove(line);
            Recalculate();
        }
    }

    // ---------- Totals ----------
    private decimal VatRate => _catalog?.VatRatePercent ?? 0m;
    private decimal Subtotal => Lines.Sum(l => l.LineTotal);
    private bool DiscountIsPercent => DiscountTypePicker.SelectedIndex == 1;
    private decimal Discount
    {
        get
        {
            var raw = ParseMoney(DiscountEntry.Text);
            var amount = DiscountIsPercent ? decimal.Round(Subtotal * raw / 100m, 2, MidpointRounding.AwayFromZero) : raw;
            return Math.Min(amount, Subtotal);
        }
    }
    private decimal NetSales => Subtotal - Discount;
    private decimal Vat => decimal.Round(NetSales * VatRate / 100m, 2, MidpointRounding.AwayFromZero);
    private decimal GrandTotal => NetSales + Vat;

    private void OnDiscountChanged(object? sender, TextChangedEventArgs e) => Recalculate();
    private void OnDiscountTypeChanged(object? sender, EventArgs e) => Recalculate();

    private void OnPaidChanged(object? sender, TextChangedEventArgs e) => Recalculate();
    private void OnPayFullClicked(object? sender, EventArgs e) => PaidEntry.Text = GrandTotal.ToString("0.##", CultureInfo.InvariantCulture);
    private void OnPayLaterClicked(object? sender, EventArgs e) => PaidEntry.Text = "0";

    private void Recalculate()
    {
        ItemsHeader.Text = $"Items ({Lines.Count} line(s), {Lines.Sum(l => l.Quantity):0.##} pieces)";
        NoItemsLabel.IsVisible = Lines.Count == 0;
        LinesCard.IsVisible = Lines.Count > 0;
        VatCaption.Text = VatRate > 0 ? $"VAT ({VatRate:0.##}%)" : "VAT (not charged)";
        SubtotalLabel.Text = Fmt.Money(Subtotal);
        var hasDiscount = Discount > 0;
        DiscountRow.IsVisible = DiscountReasonEntry.IsVisible = hasDiscount;
        DiscountLabel.Text = $"-{Fmt.Money(Discount)}";
        DiscountCaption.Text = _session.IsBusinessAdmin
            ? "Discount (optional)"
            : $"Discount (optional, max {_session.Session?.Business?.MaxAttendantDiscountPercent ?? 0:0.##}% for attendants)";
        VatLabel.Text = Fmt.Money(Vat);
        GrandTotalLabel.Text = Fmt.Money(GrandTotal);

        var paid = ParseMoney(PaidEntry.Text);
        var balance = GrandTotal - paid;
        BalanceLabel.Text = Fmt.Money(Math.Max(0m, balance));
        PaymentStatusLabel.Text = Lines.Count == 0 ? "Balance"
            : paid <= 0 ? "Balance · pay later"
            : balance < 0 ? "Paid is more than total!"
            : balance == 0 ? "Balance · full payment" : "Balance · part payment";
        PaymentStatusLabel.TextColor = balance < 0 ? Color.FromArgb("#C0392B") : Color.FromArgb("#5C6F82");
    }

    // ---------- Save ----------
    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        ErrorLabel.IsVisible = false;
        if (_customer is null) { ShowError("Select or register the customer first."); return; }
        if (Lines.Count == 0) { ShowError("Add at least one item."); return; }
        var paid = ParseMoney(PaidEntry.Text);
        if (paid > GrandTotal) { ShowError("Amount paid cannot be more than the grand total."); return; }

        SaveButton.IsEnabled = false;
        SaveButton.Text = "";
        Busy.IsVisible = Busy.IsRunning = true;
        try
        {
            var invoice = await _api.CreateInvoiceAsync(new CreateInvoiceRequest(
                _customer.Id,
                Lines.Select(l => new CreateInvoiceLineRequest(l.GarmentId, l.ServiceId, l.Quantity)).ToList(),
                paid,
                Methods[Math.Max(0, MethodPicker.SelectedIndex)],
                Notes: string.IsNullOrWhiteSpace(NotesEntry.Text) ? null : NotesEntry.Text.Trim(),
                DiscountAmount: Discount > 0 && !DiscountIsPercent ? Discount : null,
                DiscountPercent: Discount > 0 && DiscountIsPercent ? ParseMoney(DiscountEntry.Text) : null,
                DiscountReason: string.IsNullOrWhiteSpace(DiscountReasonEntry.Text) ? null : DiscountReasonEntry.Text.Trim()));

            ResetForm();
            // Saved first — the receipt/PDF on the next screen is generated from the stored invoice.
            await Shell.Current.GoToAsync($"{nameof(InvoiceDetailPage)}?id={invoice.Id}");
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex))
                ShowError(ex.Message);
        }
        finally
        {
            SaveButton.IsEnabled = true;
            SaveButton.Text = "Save Invoice";
            Busy.IsVisible = Busy.IsRunning = false;
        }
    }

    private async void OnClearClicked(object? sender, EventArgs e)
    {
        if (Lines.Count == 0 && _customer is null) return;
        if (await DisplayAlertAsync("Clear invoice", "Discard this unsaved invoice?", "Discard", "Keep"))
            ResetForm();
    }

    private void ResetForm()
    {
        Lines.Clear();
        EndEdit();
        PaidEntry.Text = "0";
        NotesEntry.Text = string.Empty;
        DiscountEntry.Text = string.Empty;
        DiscountReasonEntry.Text = string.Empty;
        MethodPicker.SelectedIndex = 0;
        OnChangeCustomerClicked(null, EventArgs.Empty);
        Recalculate();
    }

    private void ShowError(string message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = true;
    }

    private decimal ParseQty() => ParseMoney(QtyEntry.Text);

    private static decimal ParseMoney(string? raw)
    {
        var cleaned = new string((raw ?? string.Empty).Where(c => char.IsDigit(c) || c == '.').ToArray());
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }
}

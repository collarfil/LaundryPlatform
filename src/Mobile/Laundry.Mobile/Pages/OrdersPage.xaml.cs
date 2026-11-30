using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>Search invoices by number or customer phone and see each order's current status and balance.</summary>
public partial class OrdersPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private CancellationTokenSource? _debounce;

    public OrdersPage(LaundryApiClient api, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _navigator = navigator;
        StatusPicker.ItemsSource = new[] { "All statuses", "Owing a balance" }
            .Concat(OrderStatuses.Pipeline.Select(Fmt.Status)).Append("Cancelled").ToList();
        StatusPicker.SelectedIndex = 0;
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
            var index = StatusPicker.SelectedIndex;
            string? status = index switch
            {
                <= 1 => null,
                _ when index - 2 < OrderStatuses.Pipeline.Length => OrderStatuses.Pipeline[index - 2],
                _ => "Cancelled"
            };
            var results = await _api.SearchInvoicesAsync(SearchBar.Text, status);
            if (index == 1) results = results.Where(r => r.BalanceDue > 0 && r.Status != "Cancelled").ToList();
            InvoicesView.ItemsSource = results;
            EmptyLabel.Text = string.IsNullOrWhiteSpace(SearchBar.Text) ? "No invoices yet." : "No invoices match your search.";
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex))
                EmptyLabel.Text = ex.Message;
        }
        finally
        {
            Refresher.IsRefreshing = false;
        }
    }

    private async void OnSearch(object? sender, EventArgs e) => await LoadAsync();
    private async void OnFilterChanged(object? sender, EventArgs e) => await LoadAsync();
    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        _debounce?.Cancel();
        var cts = _debounce = new CancellationTokenSource();
        try
        {
            await Task.Delay(400, cts.Token);
            await LoadAsync();
        }
        catch (TaskCanceledException) { }
    }

    private async void OnInvoiceSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is InvoiceSummaryDto invoice)
        {
            InvoicesView.SelectedItem = null;
            await Shell.Current.GoToAsync($"{nameof(InvoiceDetailPage)}?id={invoice.Id}");
        }
    }
}

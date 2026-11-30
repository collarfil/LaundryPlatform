using System.Globalization;
using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>One garment × service price. Blank = this service is not offered for the garment.</summary>
public sealed class PriceRow
{
    public required Guid GarmentId { get; init; }
    public required Guid ServiceId { get; init; }
    public required string ServiceName { get; init; }
    public decimal? OriginalPrice { get; init; }
    public bool OriginalActive { get; init; }
    public string PriceText { get; set; } = string.Empty;

    public bool IsBlank => string.IsNullOrWhiteSpace(PriceText);
    public decimal? ParsedPrice =>
        decimal.TryParse(PriceText.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : null;
}

public sealed class GarmentGroup
{
    public required NamedItemDto Garment { get; init; }
    public required List<PriceRow> Rows { get; init; }
    public string Title => Garment.IsActive ? Garment.Name : $"{Garment.Name} (hidden)";
    public double Opacity => Garment.IsActive ? 1.0 : 0.55;
}

public partial class PriceListPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private List<GarmentGroup> _groups = [];
    private CatalogDto? _catalog;

    public PriceListPage(LaundryApiClient api, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _navigator = navigator;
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
            _catalog = await _api.GetCatalogAsync(includeInactive: true);
            var activeServices = _catalog.Services.Where(s => s.IsActive).ToList();

            _groups = _catalog.Garments
                .OrderByDescending(g => g.IsActive).ThenBy(g => g.SortOrder)
                .Select(g => new GarmentGroup
                {
                    Garment = g,
                    Rows = activeServices.Select(s =>
                    {
                        var p = _catalog.Prices.FirstOrDefault(x => x.GarmentItemId == g.Id && x.ServiceTypeId == s.Id);
                        return new PriceRow
                        {
                            GarmentId = g.Id, ServiceId = s.Id, ServiceName = s.Name,
                            OriginalPrice = p?.UnitPrice, OriginalActive = p?.IsActive ?? false,
                            PriceText = p is { IsActive: true } ? p.UnitPrice.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty
                        };
                    }).ToList()
                }).ToList();

            BindableLayout.SetItemsSource(ServicesList, _catalog.Services.ToList());
            NoServicesLabel.IsVisible = _catalog.Services.Count == 0;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }

    private void OnFilterChanged(object? sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        var f = FilterBar.Text?.Trim() ?? string.Empty;
        var visible = string.IsNullOrEmpty(f) ? _groups : _groups.Where(g => g.Garment.Name.Contains(f, StringComparison.OrdinalIgnoreCase)).ToList();
        BindableLayout.SetItemsSource(GroupsList, visible);
        NoItemsLabel.IsVisible = _groups.Count == 0;
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        var rows = _groups.SelectMany(g => g.Rows).ToList();
        var invalid = rows.FirstOrDefault(r => !r.IsBlank && r.ParsedPrice is null);
        if (invalid is not null)
        {
            var garment = _groups.First(g => g.Garment.Id == invalid.GarmentId).Garment.Name;
            await DisplayAlertAsync("Invalid price", $"Check the price for {garment} – {invalid.ServiceName}.", "OK");
            return;
        }

        var changes = new List<UpsertPriceRequest>();
        foreach (var r in rows)
        {
            if (!r.IsBlank && (r.ParsedPrice != r.OriginalPrice || !r.OriginalActive))
                changes.Add(new UpsertPriceRequest(r.GarmentId, r.ServiceId, r.ParsedPrice!.Value, true));
            else if (r.IsBlank && r.OriginalActive && r.OriginalPrice is { } old)
                changes.Add(new UpsertPriceRequest(r.GarmentId, r.ServiceId, old, false)); // stop offering
        }

        if (changes.Count == 0)
        {
            await DisplayAlertAsync("Price list", "No changes to save.", "OK");
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            await _api.SavePricesAsync(changes);
            await DisplayAlertAsync("Saved", $"{changes.Count} price(s) updated. New invoices use the new prices.", "OK");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Could not save", ex.Message, "OK");
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private async void OnAddGarmentClicked(object? sender, EventArgs e)
    {
        if (_catalog is { Services.Count: 0 })
        {
            await DisplayAlertAsync("Add services first", "Add at least one service type (e.g. Wash & Iron) before adding items.", "OK");
            return;
        }
        await AddAsync("New item", "Item name (e.g. Shirt, Agbada, Duvet, School Uniform):", _api.AddGarmentAsync, "Now enter its prices and tap Save Prices.");
    }

    private async void OnAddServiceClicked(object? sender, EventArgs e) =>
        await AddAsync("New service", "Service name (e.g. Wash & Iron, Dry Clean, Express):", _api.AddServiceAsync,
            "Each item now has a price box for this service.");

    private async Task AddAsync(string title, string prompt, Func<string, Task<NamedItemDto>> add, string hint)
    {
        var name = await DisplayPromptAsync(title, prompt, "Add", "Cancel");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            await add(name.Trim());
            await LoadAsync();
            await DisplayAlertAsync("Added", hint, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Could not add", ex.Message, "OK");
        }
    }

    private async void OnGarmentMenuClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: GarmentGroup group }) return;
        await ManageAsync(group.Garment, "item", _api.UpdateGarmentAsync);
    }

    private async void OnServiceTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is NamedItemDto service)
            await ManageAsync(service, "service", _api.UpdateServiceAsync);
    }

    private async Task ManageAsync(NamedItemDto item, string kind, Func<Guid, string, bool, Task<NamedItemDto>> update)
    {
        var toggle = item.IsActive ? $"Hide this {kind}" : $"Show this {kind} again";
        var action = await DisplayActionSheetAsync(item.Name, "Close", null, "Rename", toggle);
        try
        {
            if (action == "Rename")
            {
                var name = await DisplayPromptAsync("Rename", $"New name for {item.Name}:", "Save", "Cancel", initialValue: item.Name);
                if (string.IsNullOrWhiteSpace(name)) return;
                await update(item.Id, name.Trim(), item.IsActive);
            }
            else if (action == toggle)
            {
                await update(item.Id, item.Name, !item.IsActive);
            }
            else return;

            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Could not update", ex.Message, "OK");
        }
    }
}

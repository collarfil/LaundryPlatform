using System.Globalization;
using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages.Admin;

/// <summary>The annual subscription price and promo codes. Only the platform owner can change these.</summary>
public sealed class AdminPricingPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private readonly Label _planLabel = AdminUi.Body();
    private readonly Entry _priceEntry;
    private readonly VerticalStackLayout _promos = new() { Spacing = 8 };
    private PlanDto? _plan;

    public AdminPricingPage(LaundryApiClient api, AppNavigator navigator)
    {
        _api = api;
        _navigator = navigator;
        Title = "Pricing & Promotions";
        BackgroundColor = AdminUi.Page;

        _priceEntry = new Entry { Keyboard = Keyboard.Numeric, Placeholder = "e.g. 50000", TextColor = AdminUi.Navy, FontSize = 18 };
        var update = AdminUi.Secondary("Update Price");
        update.Clicked += async (_, _) => await SavePriceAsync();
        var priceRow = new Grid { ColumnDefinitions = { new(), new(GridLength.Auto) }, ColumnSpacing = 8 };
        priceRow.Add(_priceEntry, 0);
        priceRow.Add(update, 1);

        var newPromo = AdminUi.Primary("+ New Promo Code");
        newPromo.Clicked += async (_, _) => await NewPromoAsync();

        var (root, body) = AdminUi.Scaffold(LoadAsync);
        body.Add(AdminUi.Card(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                AdminUi.H2("Annual subscription price"),
                AdminUi.Small("Applies immediately to new payments and renewals. No app update needed."),
                _planLabel,
                priceRow
            }
        }));
        body.Add(AdminUi.H2("Promotions"));
        body.Add(AdminUi.Small("Owners type a promo code on the payment screen. The server applies the discount and the gateway charges the reduced amount. Tap a code to switch it on or off."));
        body.Add(newPromo);
        body.Add(_promos);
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
            var overview = await _api.GetAdminOverviewAsync();
            _plan = overview.Plans.FirstOrDefault(p => p.IsActive) ?? overview.Plans.FirstOrDefault();
            _planLabel.Text = _plan is null ? "No plan configured." : $"{_plan.Name} ({_plan.Code}): {_plan.PriceDisplay}";
            _priceEntry.Text = _plan?.YearlyPrice.ToString("0.##", CultureInfo.InvariantCulture);

            var promos = await _api.GetPromoCodesAsync();
            _promos.Children.Clear();
            if (promos.Count == 0) _promos.Add(AdminUi.Small("No promo codes yet."));
            foreach (var p in promos)
                _promos.Add(AdminUi.Row(p.Title, p.Subtitle, p.IsActive ? "On" : "Off", p.IsActive ? AdminUi.Teal : AdminUi.Muted, () => _ = TogglePromoAsync(p)));
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }

    private async Task SavePriceAsync()
    {
        if (!decimal.TryParse((_priceEntry.Text ?? "").Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
        {
            await DisplayAlertAsync("Price", "Enter a valid yearly price.", "OK");
            return;
        }
        var code = _plan?.Code ?? "ANNUAL";
        if (!await DisplayAlertAsync("Change price", $"Set the {code} plan to {Fmt.Money(price)} per year?", "Update", "Cancel")) return;
        try
        {
            var updated = await _api.UpdatePlanAsync(code, new UpdatePlanRequest(price, _plan?.Currency ?? "NGN", _plan?.Name, _plan?.DurationInYears ?? 1, true));
            await DisplayAlertAsync("Price updated", $"New price: {updated.PriceDisplay}", "OK");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }

    private async Task NewPromoAsync()
    {
        var form = await FormPage.ShowAsync("New Promo Code",
        [
            new FormField("code", "Code owners will type", "e.g. EASTER20"),
            new FormField("type", "Discount type", Options: ["Percentage off (%)", "Fixed amount off (₦)"]),
            new FormField("value", "Discount value", "e.g. 20 or 10000", Keyboard.Numeric),
            new FormField("description", "Description shown to owners", "e.g. Easter offer - 20% off", Required: false),
            new FormField("days", "Valid for how many days", "blank = no end date", Keyboard.Numeric, Required: false),
            new FormField("uses", "Maximum number of uses", "blank = unlimited", Keyboard.Numeric, Required: false)
        ], "Create Promo Code");
        if (form is null) return;

        if (!decimal.TryParse(form["value"].Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || value <= 0)
        {
            await DisplayAlertAsync("Promo code", "Enter a valid discount value.", "OK");
            return;
        }
        DateTimeOffset? until = int.TryParse(form["days"], out var days) && days > 0 ? DateTimeOffset.UtcNow.AddDays(days) : null;
        int? maxUses = int.TryParse(form["uses"], out var uses) && uses > 0 ? uses : null;
        try
        {
            var promo = await _api.CreatePromoCodeAsync(new UpsertPromoCodeRequest(form["code"], form["description"],
                form["type"].StartsWith("Percentage") ? "Percent" : "FixedAmount", value, null, until, maxUses));
            await DisplayAlertAsync("Promo created", $"{promo.Title} is live.", "OK");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Could not create promo", ex.Message, "OK");
        }
    }

    private async Task TogglePromoAsync(PromoCodeDto p)
    {
        var toggle = p.IsActive ? "Switch off" : "Switch on";
        if (await DisplayActionSheetAsync(p.Title, "Close", null, toggle) != toggle) return;
        try
        {
            await _api.UpdatePromoCodeAsync(p.Id, new UpsertPromoCodeRequest(p.Code, p.Description, p.DiscountType, p.Value,
                p.ValidFromUtc, p.ValidUntilUtc, p.MaxRedemptions, !p.IsActive));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Error", ex.Message, "OK");
        }
    }
}

using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>
/// Registration steps 4-6: pick the annual plan, pay in the provider's checkout page,
/// then ask the backend to verify with the provider. The app never activates anything itself.
/// </summary>
public partial class SubscriptionPaymentPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly SessionService _session;
    private readonly AppNavigator _navigator;
    private PlanDto? _plan;
    private QuoteDto? _quote;
    private string? _pendingReference;

    public SubscriptionPaymentPage(LaundryApiClient api, SessionService session, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _session = session;
        _navigator = navigator;
        ProviderPicker.ItemsSource = new List<string> { "PAYSTACK", "FLUTTERWAVE" };
        ProviderPicker.SelectedIndex = 0;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Window is not null) Window.Resumed += OnWindowResumed;
        _pendingReference = Preferences.Default.Get("pending_payment_ref", (string?)null);
        await RefreshAsync();
        if (!string.IsNullOrEmpty(_pendingReference) && !_session.HasActiveBusinessAccess)
            await VerifyAsync(silent: true);
    }

    protected override void OnDisappearing()
    {
        if (Window is not null) Window.Resumed -= OnWindowResumed;
        base.OnDisappearing();
    }

    // When the owner returns from the Paystack/Flutterwave page, confirm the payment automatically.
    private async void OnWindowResumed(object? sender, EventArgs e)
    {
        if (!string.IsNullOrEmpty(_pendingReference))
            await VerifyAsync(silent: true);
    }

    private async Task RefreshAsync()
    {
        SetBusy(true);
        try
        {
            var plans = await _api.GetPlansAsync();
            _plan = plans.FirstOrDefault();
            PlanNameLabel.Text = _plan?.Name ?? "No plan available";
            PlanPriceLabel.Text = _plan?.PriceDisplay ?? "—";

            _session.UpdateSession(await _api.GetSessionAsync());
            Render();
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex))
                ShowMessage(ex.Message, error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void Render()
    {
        var s = _session.Session;
        BusinessNameLabel.Text = s?.Business?.Name ?? "Your business";

        var suspended = s?.Business?.Status == "Suspended";
        var active = _session.HasActiveBusinessAccess;
        StatusLabel.Text = suspended
            ? $"This business has been suspended by the platform administrator. {s?.Business?.SuspensionReason}"
            : s?.Subscription?.Summary ?? "Subscription not started.";
        StatusLabel.TextColor = suspended ? Color.FromArgb("#C0392B") : active ? Color.FromArgb("#18A999") : Color.FromArgb("#D99A32");

        // Only the business owner/admin can pay; attendants are told to contact them.
        OwnerPanel.IsVisible = _session.IsBusinessAdmin && !suspended;
        if (!_session.IsBusinessAdmin && !active)
            ShowMessage("Your business subscription is not active. Please ask the business owner to renew it.", error: true);

        PayButton.Text = active ? "Renew / Extend by 1 Year" : "Pay Now";
        VerifyCard.IsVisible = !string.IsNullOrEmpty(_pendingReference);
        ReferenceLabel.Text = $"Payment reference: {_pendingReference}";
        ContinueButton.IsVisible = active;
    }

    private async void OnPayClicked(object? sender, EventArgs e)
    {
        if (_plan is null)
        {
            ShowMessage("No subscription plan is available. Contact support.", error: true);
            return;
        }

        SetBusy(true);
        try
        {
            var provider = ProviderPicker.SelectedItem as string ?? "PAYSTACK";
            var promo = _quote?.PromoCode;
            var checkout = await _api.StartCheckoutAsync(new CheckoutRequest(_plan.Code, provider, promo));
            if (checkout.IsLifetimeFree)
            {
                await RefreshAsync();
                return;
            }

            _pendingReference = checkout.PaymentReference;
            Preferences.Default.Set("pending_payment_ref", _pendingReference);
            Render();

            if (!string.IsNullOrEmpty(checkout.AuthorizationUrl))
            {
                ShowMessage("Complete the payment in the browser, then come back and tap 'Confirm Payment'.", error: false);
                await Browser.Default.OpenAsync(checkout.AuthorizationUrl, BrowserLaunchMode.SystemPreferred);
            }
        }
        catch (Exception ex)
        {
            ShowMessage(ex.Message, error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnVerifyClicked(object? sender, EventArgs e) => await VerifyAsync(silent: false);

    private async Task VerifyAsync(bool silent)
    {
        if (string.IsNullOrEmpty(_pendingReference)) return;
        SetBusy(true);
        try
        {
            var result = await _api.VerifyPaymentAsync(new VerifyPaymentRequest(_pendingReference));
            if (result.Succeeded)
            {
                Preferences.Default.Remove("pending_payment_ref");
                _pendingReference = null;
                _session.UpdateSession(await _api.GetSessionAsync());
                Render();
                ShowMessage("Payment confirmed. Your subscription is active!", error: false);
                // Reset the promo so a later renewal starts from the normal price.
                _quote = null;
                PromoEntry.Text = string.Empty;
                PromoResultLabel.IsVisible = false;
                if (_plan is not null) PlanPriceLabel.Text = _plan.PriceDisplay;
            }
            else if (!silent)
            {
                ShowMessage($"Payment not confirmed yet: {result.FailureReason ?? result.Status}. If you just paid, wait a moment and try again.", error: true);
            }
            else
            {
                ShowMessage("Payment not confirmed yet. If you have paid, tap 'Confirm Payment'.", error: false);
            }
        }
        catch (Exception ex)
        {
            if (!silent) ShowMessage(ex.Message, error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnApplyPromoClicked(object? sender, EventArgs e)
    {
        if (_plan is null) return;
        var code = PromoEntry.Text?.Trim();
        try
        {
            _quote = await _api.GetQuoteAsync(new QuoteRequest(_plan.Code, code));
            PromoResultLabel.IsVisible = true;
            if (_quote.PromoError is not null)
            {
                PromoResultLabel.Text = _quote.PromoError;
                PromoResultLabel.TextColor = Color.FromArgb("#C0392B");
                PlanPriceLabel.Text = _plan.PriceDisplay;
                _quote = null;
                return;
            }

            PromoResultLabel.TextColor = Color.FromArgb("#118578");
            PromoResultLabel.Text = _quote.Discount > 0
                ? $"{_quote.PromoDescription}: {Fmt.Money(_quote.OriginalPrice, _quote.Currency)} − {Fmt.Money(_quote.Discount, _quote.Currency)} = {Fmt.Money(_quote.FinalPrice, _quote.Currency)}"
                : "No promo applied.";
            PlanPriceLabel.Text = $"{Fmt.Money(_quote.FinalPrice, _quote.Currency)} / year";
        }
        catch (Exception ex)
        {
            ShowMessage(ex.Message, error: true);
        }
    }

    private async void OnRefreshClicked(object? sender, EventArgs e) => await RefreshAsync();
    private async void OnContinueClicked(object? sender, EventArgs e) => await _navigator.GoHomeAsync();
    private async void OnSignOutClicked(object? sender, EventArgs e) => await _navigator.SignOutAsync();

    private void ShowMessage(string text, bool error)
    {
        MessageLabel.Text = text;
        MessageLabel.TextColor = error ? Color.FromArgb("#C0392B") : Color.FromArgb("#118578");
        MessageLabel.IsVisible = true;
    }

    private void SetBusy(bool busy)
    {
        Busy.IsVisible = Busy.IsRunning = busy;
        PayButton.IsEnabled = VerifyButton.IsEnabled = !busy;
    }
}

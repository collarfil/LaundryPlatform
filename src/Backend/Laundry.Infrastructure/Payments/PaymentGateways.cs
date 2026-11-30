using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Laundry.Application.Abstractions;
using Laundry.Domain.Common;

namespace Laundry.Infrastructure.Payments;

public sealed class PaymentGatewayOptions
{
    public string PaystackSecretKey { get; set; } = string.Empty;
    public string PaystackBaseUrl { get; set; } = "https://api.paystack.co";
    public string FlutterwaveSecretKey { get; set; } = string.Empty;
    public string FlutterwaveWebhookHash { get; set; } = string.Empty;
    public string FlutterwaveBaseUrl { get; set; } = "https://api.flutterwave.com/v3";
}

public sealed class PaystackPaymentGateway : IPaymentGateway
{
    private readonly HttpClient _httpClient;
    private readonly PaymentGatewayOptions _options;

    public string ProviderName => "PAYSTACK";

    public PaystackPaymentGateway(HttpClient httpClient, PaymentGatewayOptions options)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<PaymentInitializationResult> InitializeAsync(
        PaymentInitializationRequest request,
        CancellationToken cancellationToken = default)
    {
        var amountInKobo = decimal.ToInt64(decimal.Round(request.Amount.Amount * 100m, 0, MidpointRounding.AwayFromZero));

        using var httpRequest = new HttpRequestMessage(
            HttpMethod.Post,
            $"{_options.PaystackBaseUrl.TrimEnd('/')}/transaction/initialize");

        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.PaystackSecretKey);
        httpRequest.Content = JsonContent.Create(new
        {
            email = request.CustomerEmail,
            amount = amountInKobo,
            currency = request.Amount.Currency,
            reference = request.PaymentReference,
            callback_url = request.CallbackUrl,
            metadata = new
            {
                tenantId = request.TenantId,
                customerName = request.CustomerName,
                customerPhone = request.CustomerPhone,
                description = request.Description
            }
        });

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new PaymentInitializationResult(
                false, ProviderName, request.PaymentReference, string.Empty,
                ErrorMessage: $"Paystack initialization failed ({(int)response.StatusCode}).");
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = doc.RootElement;
        if (!root.TryGetProperty("status", out var statusProp) || !statusProp.GetBoolean())
        {
            return new PaymentInitializationResult(
                false, ProviderName, request.PaymentReference, string.Empty,
                ErrorMessage: "Paystack returned unsuccessful initialization status.");
        }

        var data = root.GetProperty("data");
        var authUrl = data.GetProperty("authorization_url").GetString() ?? string.Empty;

        return new PaymentInitializationResult(
            true, ProviderName, request.PaymentReference, authUrl);
    }

    public async Task<PaymentVerificationResult> VerifyTransactionAsync(
        string paymentReference,
        CancellationToken cancellationToken = default)
    {
        var encodedRef = Uri.EscapeDataString(paymentReference);
        using var httpRequest = new HttpRequestMessage(
            HttpMethod.Get,
            $"{_options.PaystackBaseUrl.TrimEnd('/')}/transaction/verify/{encodedRef}");

        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.PaystackSecretKey);

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new PaymentVerificationResult(
                false, ProviderName, paymentReference, string.Empty, Money.Zero(), DateTimeOffset.UtcNow,
                $"Paystack verification HTTP {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = doc.RootElement;
        if (!root.TryGetProperty("status", out var ok) || !ok.GetBoolean())
        {
            return new PaymentVerificationResult(
                false, ProviderName, paymentReference, string.Empty, Money.Zero(), DateTimeOffset.UtcNow,
                "Paystack verification status false.");
        }

        var data = root.GetProperty("data");
        var txStatus = data.TryGetProperty("status", out var s) ? s.GetString() : null;
        if (!string.Equals(txStatus, "success", StringComparison.OrdinalIgnoreCase))
        {
            return new PaymentVerificationResult(
                false, ProviderName, paymentReference, string.Empty, Money.Zero(), DateTimeOffset.UtcNow,
                $"Paystack transaction status is '{txStatus}'.");
        }

        var txId = data.TryGetProperty("id", out var idProp) ? idProp.ToString() : paymentReference;
        var amountMinor = data.GetProperty("amount").GetDecimal();
        var currency = data.TryGetProperty("currency", out var currProp) ? currProp.GetString() ?? "NGN" : "NGN";
        var paidAt = data.TryGetProperty("paid_at", out var paidAtProp)
                     && DateTimeOffset.TryParse(paidAtProp.GetString(), out var parsedDate)
            ? parsedDate
            : DateTimeOffset.UtcNow;

        return new PaymentVerificationResult(
            true,
            ProviderName,
            paymentReference,
            txId,
            new Money(amountMinor / 100m, currency),
            paidAt);
    }

    public bool IsWebhookSignatureValid(string rawBody, string signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(_options.PaystackSecretKey)
            || string.IsNullOrWhiteSpace(signatureHeader))
            return false;

        var keyBytes = Encoding.UTF8.GetBytes(_options.PaystackSecretKey);
        var bodyBytes = Encoding.UTF8.GetBytes(rawBody);
        var computedHash = HMACSHA512.HashData(keyBytes, bodyBytes);
        var expectedHex = Convert.ToHexString(computedHash).ToLowerInvariant();
        var providedHex = signatureHeader.Trim().ToLowerInvariant();

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expectedHex),
            Encoding.UTF8.GetBytes(providedHex));
    }
}

public sealed class FlutterwavePaymentGateway : IPaymentGateway
{
    private readonly HttpClient _httpClient;
    private readonly PaymentGatewayOptions _options;

    public string ProviderName => "FLUTTERWAVE";

    public FlutterwavePaymentGateway(HttpClient httpClient, PaymentGatewayOptions options)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<PaymentInitializationResult> InitializeAsync(
        PaymentInitializationRequest request,
        CancellationToken cancellationToken = default)
    {
        using var httpRequest = new HttpRequestMessage(
            HttpMethod.Post,
            $"{_options.FlutterwaveBaseUrl.TrimEnd('/')}/payments");

        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.FlutterwaveSecretKey);
        httpRequest.Content = JsonContent.Create(new
        {
            tx_ref = request.PaymentReference,
            amount = request.Amount.Amount,
            currency = request.Amount.Currency,
            redirect_url = request.CallbackUrl,
            customer = new
            {
                email = request.CustomerEmail,
                phonenumber = request.CustomerPhone,
                name = request.CustomerName
            },
            customizations = new
            {
                title = "Clean Wash Subscription",
                description = request.Description
            }
        });

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new PaymentInitializationResult(
                false, ProviderName, request.PaymentReference, string.Empty,
                ErrorMessage: $"Flutterwave initialization failed ({(int)response.StatusCode}).");
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = doc.RootElement;
        if (!root.TryGetProperty("status", out var st)
            || !string.Equals(st.GetString(), "success", StringComparison.OrdinalIgnoreCase))
        {
            return new PaymentInitializationResult(
                false, ProviderName, request.PaymentReference, string.Empty,
                ErrorMessage: "Flutterwave returned unsuccessful initialization status.");
        }

        var link = root.GetProperty("data").GetProperty("link").GetString() ?? string.Empty;
        return new PaymentInitializationResult(true, ProviderName, request.PaymentReference, link);
    }

    public async Task<PaymentVerificationResult> VerifyTransactionAsync(
        string paymentReference,
        CancellationToken cancellationToken = default)
    {
        var encodedTxRef = Uri.EscapeDataString(paymentReference);
        using var httpRequest = new HttpRequestMessage(
            HttpMethod.Get,
            $"{_options.FlutterwaveBaseUrl.TrimEnd('/')}/transactions/verify_by_reference?tx_ref={encodedTxRef}");

        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.FlutterwaveSecretKey);

        using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new PaymentVerificationResult(
                false, ProviderName, paymentReference, string.Empty, Money.Zero(), DateTimeOffset.UtcNow,
                $"Flutterwave verification HTTP {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = doc.RootElement;
        if (!root.TryGetProperty("status", out var st)
            || !string.Equals(st.GetString(), "success", StringComparison.OrdinalIgnoreCase))
        {
            return new PaymentVerificationResult(
                false, ProviderName, paymentReference, string.Empty, Money.Zero(), DateTimeOffset.UtcNow,
                "Flutterwave verification status not successful.");
        }

        var data = root.GetProperty("data");
        var txStatus = data.TryGetProperty("status", out var s) ? s.GetString() : null;
        if (!string.Equals(txStatus, "successful", StringComparison.OrdinalIgnoreCase))
        {
            return new PaymentVerificationResult(
                false, ProviderName, paymentReference, string.Empty, Money.Zero(), DateTimeOffset.UtcNow,
                $"Flutterwave transaction status is '{txStatus}'.");
        }

        var txId = data.TryGetProperty("id", out var idProp) ? idProp.ToString() : paymentReference;
        var amount = data.GetProperty("amount").GetDecimal();
        var currency = data.TryGetProperty("currency", out var currProp) ? currProp.GetString() ?? "NGN" : "NGN";
        var paidAt = data.TryGetProperty("created_at", out var createdProp)
                     && DateTimeOffset.TryParse(createdProp.GetString(), out var parsedDate)
            ? parsedDate
            : DateTimeOffset.UtcNow;

        return new PaymentVerificationResult(
            true,
            ProviderName,
            paymentReference,
            txId,
            new Money(amount, currency),
            paidAt);
    }

    public bool IsWebhookSignatureValid(string rawBody, string signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(_options.FlutterwaveWebhookHash)
            || string.IsNullOrWhiteSpace(signatureHeader))
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(_options.FlutterwaveWebhookHash.Trim()),
            Encoding.UTF8.GetBytes(signatureHeader.Trim()));
    }
}
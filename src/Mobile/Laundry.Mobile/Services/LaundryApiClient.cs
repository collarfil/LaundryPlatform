using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Laundry.Mobile.Models;

namespace Laundry.Mobile.Services;

public sealed class LaundryApiClient(HttpClient http, ApiConfig config)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ---------- Auth ----------
    public Task<AuthResponse> RegisterBusinessAsync(RegisterBusinessRequest r) => SendAsync<AuthResponse>(HttpMethod.Post, "auth/register-business", r);
    public Task<RegisterIntentDto> RegisterSuperAdminIntentAsync() => SendAsync<RegisterIntentDto>(HttpMethod.Post, "auth/admin/register-intent");
    public Task<OwnerStatusDto> GetOwnerStatusAsync() => SendAsync<OwnerStatusDto>(HttpMethod.Get, "auth/admin/status");
    public Task<AuthResponse> RegisterOwnerAsync(OwnerRegisterRequest r) => SendAsync<AuthResponse>(HttpMethod.Post, "auth/admin/register", r);
    public Task<List<BlockedClientDto>> GetBlockedAsync() => SendAsync<List<BlockedClientDto>>(HttpMethod.Get, "admin/blocked");
    public Task<JsonElement> LiftBlockAsync(Guid id) => SendAsync<JsonElement>(HttpMethod.Post, $"admin/blocked/{id}/lift");
    public Task<TotpStatusDto> GetTotpStatusAsync() => SendAsync<TotpStatusDto>(HttpMethod.Get, "auth/admin/2fa");
    public Task<TotpSetupDto> StartTotpSetupAsync() => SendAsync<TotpSetupDto>(HttpMethod.Post, "auth/admin/2fa/setup");
    public Task<AuthResponse> EnableTotpAsync(string code) => SendAsync<AuthResponse>(HttpMethod.Post, "auth/admin/2fa/enable", new TotpCodeRequest(code));
    public Task<AuthResponse> DisableTotpAsync(string code) => SendAsync<AuthResponse>(HttpMethod.Post, "auth/admin/2fa/disable", new TotpCodeRequest(code));
    public Task<List<AuditEventDto>> GetPlatformAuditAsync() => SendAsync<List<AuditEventDto>>(HttpMethod.Get, "admin/audit");
    public Task<List<AuditEventDto>> GetBusinessAuditAsync() => SendAsync<List<AuditEventDto>>(HttpMethod.Get, "business/audit");
    public Task<AuthResponse> LoginAsync(LoginRequest r) => SendAsync<AuthResponse>(HttpMethod.Post, "auth/login", r);
    public Task<AuthResponse> ChangePasswordAsync(ChangePasswordRequest r) => SendAsync<AuthResponse>(HttpMethod.Post, "auth/change-password", r);
    public Task<SessionDto> GetSessionAsync() => SendAsync<SessionDto>(HttpMethod.Get, "auth/me");
    public Task LogoutAllDevicesAsync() => SendAsync<JsonElement>(HttpMethod.Post, "auth/logout-all");

    // ---------- Subscription ----------
    public Task<List<PlanDto>> GetPlansAsync() => SendAsync<List<PlanDto>>(HttpMethod.Get, "subscriptions/plans");
    public Task<QuoteDto> GetQuoteAsync(QuoteRequest r) => SendAsync<QuoteDto>(HttpMethod.Post, "subscriptions/quote", r);
    public Task<CheckoutResponse> StartCheckoutAsync(CheckoutRequest r) => SendAsync<CheckoutResponse>(HttpMethod.Post, "subscriptions/checkout", r);
    public Task<VerifyPaymentResponse> VerifyPaymentAsync(VerifyPaymentRequest r) => SendAsync<VerifyPaymentResponse>(HttpMethod.Post, "subscriptions/verify", r, allowError: HttpStatusCode.UnprocessableEntity);

    // ---------- Super admin ----------
    public Task<AdminOverviewDto> GetAdminOverviewAsync() => SendAsync<AdminOverviewDto>(HttpMethod.Get, "admin/overview");
    public Task<PlanDto> UpdatePlanAsync(string code, UpdatePlanRequest r) => SendAsync<PlanDto>(HttpMethod.Put, $"admin/plans/{Uri.EscapeDataString(code)}", r);
    public Task<BusinessDto> SuspendBusinessAsync(Guid id, string? reason) => SendAsync<BusinessDto>(HttpMethod.Post, $"admin/businesses/{id}/suspend", new SuspendBusinessRequest(reason));
    public Task<BusinessDto> ReactivateBusinessAsync(Guid id) => SendAsync<BusinessDto>(HttpMethod.Post, $"admin/businesses/{id}/reactivate");

    public Task<JsonElement> SetComplimentaryAsync(Guid businessId, bool enabled) =>
        SendAsync<JsonElement>(HttpMethod.Post, $"admin/businesses/{businessId}/complimentary", new ComplimentaryAccessRequest(enabled));
    public Task<List<PromoCodeDto>> GetPromoCodesAsync() => SendAsync<List<PromoCodeDto>>(HttpMethod.Get, "admin/promo-codes");
    public Task<PromoCodeDto> CreatePromoCodeAsync(UpsertPromoCodeRequest r) => SendAsync<PromoCodeDto>(HttpMethod.Post, "admin/promo-codes", r);
    public Task<PromoCodeDto> UpdatePromoCodeAsync(Guid id, UpsertPromoCodeRequest r) => SendAsync<PromoCodeDto>(HttpMethod.Put, $"admin/promo-codes/{id}", r);

    // ---------- Business admin ----------
    public Task<BusinessDto> GetBusinessAsync() => SendAsync<BusinessDto>(HttpMethod.Get, "business/profile");
    public Task<BusinessDto> UpdateBusinessAsync(UpdateBusinessRequest r) => SendAsync<BusinessDto>(HttpMethod.Put, "business/profile", r);
    public Task<List<UserDto>> GetStaffAsync() => SendAsync<List<UserDto>>(HttpMethod.Get, "business/staff");
    public Task<UserDto> CreateStaffAsync(CreateStaffRequest r) => SendAsync<UserDto>(HttpMethod.Post, "business/staff", r);
    public Task<UserDto> UpdateStaffAsync(Guid id, UpdateStaffRequest r) => SendAsync<UserDto>(HttpMethod.Put, $"business/staff/{id}", r);

    // ---------- Catalog ----------
    public Task<CatalogDto> GetCatalogAsync(bool includeInactive = false) =>
        SendAsync<CatalogDto>(HttpMethod.Get, includeInactive ? "catalog?includeInactive=true" : "catalog");
    public Task<NamedItemDto> AddGarmentAsync(string name) => SendAsync<NamedItemDto>(HttpMethod.Post, "catalog/garments", new UpsertNamedItemRequest(name));
    public Task<NamedItemDto> AddServiceAsync(string name) => SendAsync<NamedItemDto>(HttpMethod.Post, "catalog/services", new UpsertNamedItemRequest(name));
    public Task<NamedItemDto> UpdateGarmentAsync(Guid id, string name, bool isActive) => SendAsync<NamedItemDto>(HttpMethod.Put, $"catalog/garments/{id}", new UpsertNamedItemRequest(name, isActive));
    public Task<NamedItemDto> UpdateServiceAsync(Guid id, string name, bool isActive) => SendAsync<NamedItemDto>(HttpMethod.Put, $"catalog/services/{id}", new UpsertNamedItemRequest(name, isActive));
    public Task SavePricesAsync(IReadOnlyList<UpsertPriceRequest> prices) => SendAsync<JsonElement>(HttpMethod.Put, "catalog/prices", prices);

    // ---------- Customers ----------
    public Task<List<CustomerDto>> SearchCustomersAsync(string? q) =>
        SendAsync<List<CustomerDto>>(HttpMethod.Get, string.IsNullOrWhiteSpace(q) ? "customers" : $"customers?q={Uri.EscapeDataString(q.Trim())}");
    public Task<CustomerDto> CreateCustomerAsync(UpsertCustomerRequest r) => SendAsync<CustomerDto>(HttpMethod.Post, "customers", r);
    public Task<CustomerDto> GetCustomerAsync(Guid id) => SendAsync<CustomerDto>(HttpMethod.Get, $"customers/{id}");
    public Task<CustomerDto> UpdateCustomerAsync(Guid id, UpsertCustomerRequest r) => SendAsync<CustomerDto>(HttpMethod.Put, $"customers/{id}", r);
    public Task<List<DebtorDto>> GetDebtorsAsync() => SendAsync<List<DebtorDto>>(HttpMethod.Get, "customers/debtors");
    public Task<List<InvoiceSummaryDto>> GetCustomerInvoicesAsync(Guid customerId) => SendAsync<List<InvoiceSummaryDto>>(HttpMethod.Get, $"customers/{customerId}/invoices");

    // ---------- Invoices ----------
    public Task<InvoiceDto> CreateInvoiceAsync(CreateInvoiceRequest r) => SendAsync<InvoiceDto>(HttpMethod.Post, "invoices", r);
    public Task<InvoiceDto> GetInvoiceAsync(Guid id) => SendAsync<InvoiceDto>(HttpMethod.Get, $"invoices/{id}");
    public Task<InvoiceDto> RecordPaymentAsync(Guid id, RecordPaymentRequest r) => SendAsync<InvoiceDto>(HttpMethod.Post, $"invoices/{id}/payments", r);
    public Task<InvoiceDto> ChangeStatusAsync(Guid id, ChangeStatusRequest r) => SendAsync<InvoiceDto>(HttpMethod.Post, $"invoices/{id}/status", r);

    public Task<InvoiceDto> CollectAsync(Guid id, CollectRequest r) => SendAsync<InvoiceDto>(HttpMethod.Post, $"invoices/{id}/collect", r);

    // ---------- Expenses ----------
    public Task<List<string>> GetExpenseCategoriesAsync() => SendAsync<List<string>>(HttpMethod.Get, "expenses/categories");
    public Task<List<ExpenseDto>> GetExpensesAsync(DateOnly from, DateOnly to) => SendAsync<List<ExpenseDto>>(HttpMethod.Get, $"expenses?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
    public Task<ExpenseDto> CreateExpenseAsync(UpsertExpenseRequest r) => SendAsync<ExpenseDto>(HttpMethod.Post, "expenses", r);
    public Task<ExpenseDto> UpdateExpenseAsync(Guid id, UpsertExpenseRequest r) => SendAsync<ExpenseDto>(HttpMethod.Put, $"expenses/{id}", r);
    public async Task DeleteExpenseAsync(Guid id)
    {
        using var response = await http.DeleteAsync(Url($"expenses/{id}"));
        await EnsureSuccessAsync(response);
    }

    // ---------- Accounting: income ----------
    public Task<List<IncomeDto>> GetIncomeAsync(DateOnly from, DateOnly to) => SendAsync<List<IncomeDto>>(HttpMethod.Get, $"income?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");
    public Task<IncomeDto> CreateIncomeAsync(UpsertIncomeRequest r) => SendAsync<IncomeDto>(HttpMethod.Post, "income", r);
    public Task<IncomeDto> UpdateIncomeAsync(Guid id, UpsertIncomeRequest r) => SendAsync<IncomeDto>(HttpMethod.Put, $"income/{id}", r);
    public async Task DeleteIncomeAsync(Guid id)
    {
        using var response = await http.DeleteAsync(Url($"income/{id}"));
        await EnsureSuccessAsync(response);
    }

    // ---------- Reports ----------
    public Task<List<ReportInfoDto>> GetReportCatalogAsync() => SendAsync<List<ReportInfoDto>>(HttpMethod.Get, "reports");
    public Task<DashboardDto> GetDashboardAsync() => SendAsync<DashboardDto>(HttpMethod.Get, "reports/dashboard");
    public Task<ReportDto> GetReportAsync(string key, string query) => SendAsync<ReportDto>(HttpMethod.Get, $"reports/{key}?{query}");
    public async Task<byte[]> DownloadReportPdfAsync(string key, string query)
    {
        using var response = await http.GetAsync(Url($"reports/{key}/pdf?{query}"));
        await EnsureSuccessAsync(response);
        return await response.Content.ReadAsByteArrayAsync();
    }

    // ---------- Super admin maintenance ----------
    public Task<BackupListDto> GetBackupsAsync() => SendAsync<BackupListDto>(HttpMethod.Get, "admin/backups");
    public Task<BackupFileInfo> RunBackupAsync() => SendAsync<BackupFileInfo>(HttpMethod.Post, "admin/backups");

    public Task<List<InvoiceSummaryDto>> SearchInvoicesAsync(string? q, string? status = null)
    {
        var parts = new List<string> { "take=100" };
        if (!string.IsNullOrWhiteSpace(q)) parts.Add($"q={Uri.EscapeDataString(q.Trim())}");
        if (!string.IsNullOrWhiteSpace(status)) parts.Add($"status={status}");
        return SendAsync<List<InvoiceSummaryDto>>(HttpMethod.Get, $"invoices?{string.Join('&', parts)}");
    }

    public async Task<byte[]> DownloadInvoicePdfAsync(Guid id)
    {
        using var response = await http.GetAsync(Url($"invoices/{id}/pdf"));
        await EnsureSuccessAsync(response);
        return await response.Content.ReadAsByteArrayAsync();
    }

    public async Task<string> GetReceiptTextAsync(Guid id, int width = 32)
    {
        using var response = await http.GetAsync(Url($"invoices/{id}/receipt?width={width}"));
        await EnsureSuccessAsync(response);
        return await response.Content.ReadAsStringAsync();
    }

    // ---------- Plumbing ----------
    private Uri Url(string path) => new($"{config.BaseUrl}/api/v1/{path}");

    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

    private static bool IsTransient(HttpStatusCode code) =>
        code is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, HttpStatusCode? allowError = null)
    {
        // Reads are retried when the network blips or the server is waking up (502/503/504).
        // Writes (payments, invoices) are never retried automatically, so nothing is recorded twice.
        var canRetry = method == HttpMethod.Get;
        HttpResponseMessage response;
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, Url(path));
            if (body is not null)
                request.Content = JsonContent.Create(body, body.GetType(), options: Json);
            try
            {
                response = await http.SendAsync(request);
                if (canRetry && attempt < RetryDelays.Length && IsTransient(response.StatusCode))
                {
                    response.Dispose();
                    await Task.Delay(RetryDelays[attempt]);
                    continue;
                }
                break;
            }
            catch (HttpRequestException) when (canRetry && attempt < RetryDelays.Length)
            {
                await Task.Delay(RetryDelays[attempt]);
            }
            catch (HttpRequestException)
            {
                throw new ApiException(0, Connectivity.Current.NetworkAccess != NetworkAccess.Internet
                    ? "No internet connection. Check your data or Wi-Fi and try again."
                    : "Cannot reach the Clean Wash server right now. Please try again in a moment.");
            }
            catch (TaskCanceledException)
            {
                throw new ApiException(HttpStatusCode.RequestTimeout, "The server took too long to respond. If it was asleep it should be awake now. Please try again.");
            }
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode && response.StatusCode != allowError)
                await EnsureSuccessAsync(response);

            if (typeof(T) == typeof(JsonElement) && response.Content.Headers.ContentLength == 0)
                return default!;

            return await response.Content.ReadFromJsonAsync<T>(Json)
                   ?? throw new ApiException(response.StatusCode, "The server returned an empty response.");
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;

        string message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Your session has expired. Please sign in again.",
            HttpStatusCode.Forbidden => "You do not have permission to do that.",
            _ => $"Request failed ({(int)response.StatusCode})."
        };
        string? code = null;
        try
        {
            var text = await response.Content.ReadAsStringAsync();
            if (!string.IsNullOrWhiteSpace(text))
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("message", out var m) && m.GetString() is { Length: > 0 } msg) message = msg;
                if (doc.RootElement.TryGetProperty("failureReason", out var f) && f.GetString() is { Length: > 0 } fr) message = fr;
                if (doc.RootElement.TryGetProperty("code", out var c)) code = c.GetString();
            }
        }
        catch (JsonException) { /* non-JSON error body */ }

        throw new ApiException(response.StatusCode, message, code);
    }
}

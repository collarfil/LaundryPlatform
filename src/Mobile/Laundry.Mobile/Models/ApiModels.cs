using System.Globalization;

namespace Laundry.Mobile.Models;

// Mirrors the backend contracts (src/Backend/Laundry.Api/Contracts/ApiContracts.cs).
// Enums are exchanged as strings.

public static class Fmt
{
    private static readonly CultureInfo Ng = CultureInfo.GetCultureInfo("en-NG");
    private static readonly TimeSpan Wat = TimeSpan.FromHours(1);

    public static string Money(decimal value, string currency = "NGN") =>
        currency == "NGN" ? $"₦{value.ToString("N2", Ng)}" : $"{currency} {value.ToString("N2", Ng)}";

    public static string Date(DateTimeOffset value) => value.ToOffset(Wat).ToString("dd/MM/yyyy HH:mm", Ng);
    public static string DateOnly(DateTimeOffset value) => value.ToOffset(Wat).ToString("dd/MM/yyyy", Ng);

    public static string Status(string status) => status switch
    {
        "QualityCheck" => "Quality Check",
        "ReadyForCollection" => "Ready for Collection",
        "PartiallyPaid" => "Partially Paid",
        "BankTransfer" => "Bank Transfer",
        "Pos" => "POS",
        "PendingSubscription" => "Awaiting subscription",
        "PendingPayment" => "Awaiting payment",
        "BusinessAdmin" => "Business Admin",
        "SuperAdmin" => "Super Admin",
        "SubscriptionExpired" => "Subscription expired",
        _ => status
    };
}

public static class OrderStatuses
{
    public static readonly string[] Pipeline =
        ["Received", "Sorting", "Washing", "Drying", "Ironing", "QualityCheck", "ReadyForCollection", "Collected"];
}

// ---------- Auth & session ----------
public sealed record RegisterBusinessRequest(string BusinessName, string OwnerFullName, string PhoneNumber, string Email, string Password);
public sealed record LoginRequest(string Email, string Password, string? Code = null);
public sealed record RegisterIntentDto(bool Allowed, string? Message, bool SetupKeyRequired);
public sealed record TotpSetupDto(string Secret, string OtpAuthUri);
public sealed record TotpCodeRequest(string Code);
public sealed record TotpStatusDto(bool Enabled);
public sealed record AuditEventDto(DateTimeOffset AtUtc, string UserName, string Action, string Details, string? IpAddress, Guid? TenantId, string? DeviceId = null)
{
    public string Title => $"{Action} · {UserName}";
    public string Subtitle => $"{Fmt.Date(AtUtc)}{(string.IsNullOrEmpty(IpAddress) ? "" : $" · IP {IpAddress}")}{(string.IsNullOrEmpty(DeviceId) ? "" : $" · device {DeviceId[..Math.Min(8, DeviceId.Length)]}…")}\n{Details}";
}
public sealed record OwnerStatusDto(bool Registered, bool SetupKeyRequired, bool Blocked);
public sealed record OwnerRegisterRequest(string FullName, string Email, string Password, string? SetupKey);
public sealed record BlockedClientDto(Guid Id, string? DeviceId, string? IpAddress, string Reason, DateTimeOffset BlockedAtUtc, DateTimeOffset? BlockedUntilUtc)
{
    public string Title => $"Device {(DeviceId is null ? "unknown" : DeviceId[..Math.Min(8, DeviceId.Length)] + "…")} · IP {IpAddress ?? "unknown"}";
    public string Subtitle => $"{Reason}\nBarred {Fmt.Date(BlockedAtUtc)}{(BlockedUntilUtc is { } u ? $" until {Fmt.DateOnly(u)}" : " permanently")}";
}
public sealed record AuthResponse(string Token, DateTimeOffset ExpiresAtUtc, SessionDto Session);
public sealed record SessionDto(UserDto User, BusinessDto? Business, SubscriptionStatusDto? Subscription);

public sealed record UserDto(Guid Id, string FullName, string Email, string? PhoneNumber, string Role, bool IsActive, Guid? TenantId,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? LastLoginAtUtc)
{
    public string RoleDisplay => Fmt.Status(Role);
    public string StatusDisplay => IsActive ? "Active" : "Deactivated";
    public string Subtitle => $"{Email} · {RoleDisplay} · {StatusDisplay}";
}

public sealed record BusinessDto(Guid Id, string Name, string OwnerName, string Email, string PhoneNumber, string? Address, string? BranchName,
    string Currency, bool VatEnabled, decimal VatRatePercent, string InvoicePrefix, string Status, string? SuspensionReason,
    decimal MaxAttendantDiscountPercent = 10m);

public sealed record SubscriptionStatusDto(string Status, bool HasActiveAccess, DateTimeOffset? CurrentPeriodStartUtc,
    DateTimeOffset? CurrentPeriodEndUtc, string? PlanCode, string? PlanName, int? DaysRemaining)
{
    public string Summary => Status == "LifetimeFree"
        ? "Complimentary access (free, never expires)"
        : HasActiveAccess
            ? $"Active until {(CurrentPeriodEndUtc is { } end ? Fmt.DateOnly(end) : "—")} ({DaysRemaining} days left)"
            : $"Not active ({Fmt.Status(Status)})";
}

// ---------- Subscriptions ----------
public sealed record PlanDto(Guid Id, string Code, string Name, int DurationInYears, decimal YearlyPrice, string Currency, bool IsActive, DateTimeOffset UpdatedAtUtc)
{
    public string PriceDisplay => $"{Fmt.Money(YearlyPrice, Currency)} / year";
}
public sealed record CheckoutRequest(string PlanCode, string Provider, string? PromoCode = null);
public sealed record QuoteRequest(string PlanCode, string? PromoCode);
public sealed record QuoteDto(string PlanCode, string PlanName, decimal OriginalPrice, decimal Discount, decimal FinalPrice, string Currency,
    string? PromoCode, string? PromoDescription, string? PromoError);
public sealed record PromoCodeDto(Guid Id, string Code, string Description, string DiscountType, decimal Value,
    DateTimeOffset? ValidFromUtc, DateTimeOffset? ValidUntilUtc, int? MaxRedemptions, int RedemptionCount, bool IsActive, string? NotUsableReason)
{
    public string Title => DiscountType == "Percent" ? $"{Code} · {Value:0.##}% off" : $"{Code} · {Fmt.Money(Value)} off";
    public string Subtitle => $"{Description} · used {RedemptionCount}{(MaxRedemptions is { } m ? $"/{m}" : "")}"
        + (ValidUntilUtc is { } u ? $" · until {Fmt.DateOnly(u)}" : "")
        + (NotUsableReason is null ? " · LIVE" : $" · {NotUsableReason}");
}
public sealed record UpsertPromoCodeRequest(string Code, string? Description, string DiscountType, decimal Value,
    DateTimeOffset? ValidFromUtc = null, DateTimeOffset? ValidUntilUtc = null, int? MaxRedemptions = null, bool IsActive = true);
public sealed record ComplimentaryAccessRequest(bool Enabled);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record CheckoutResponse(bool IsLifetimeFree, string Status, string? PaymentReference, string? AuthorizationUrl, DateTimeOffset? CurrentPeriodEndUtc);
public sealed record VerifyPaymentRequest(string PaymentReference);
public sealed record VerifyPaymentResponse(bool Succeeded, string Status, string PaymentReference, DateTimeOffset? CurrentPeriodEndUtc, string? FailureReason);
public sealed record SubscriptionPaymentDto(Guid Id, Guid TenantId, string? BusinessName, string Provider, string PaymentReference, decimal ExpectedAmount,
    decimal? VerifiedAmount, string Currency, bool IsVerifiedAndPaid, string? FailureReason, DateTimeOffset CreatedAtUtc, DateTimeOffset? VerifiedAtUtc,
    string? PromoCode = null, decimal DiscountAmount = 0m)
{
    public string Title => $"{BusinessName ?? "Business"} · {Fmt.Money(VerifiedAmount ?? ExpectedAmount, Currency)}";
    public string Subtitle => $"{Provider} · {Fmt.Date(CreatedAtUtc)} · {(IsVerifiedAndPaid ? "Verified" : FailureReason ?? "Pending")}";
}

// ---------- Super admin ----------
public sealed record UpdatePlanRequest(decimal YearlyPriceAmount, string? Currency = "NGN", string? Name = null, int? DurationInYears = 1, bool? IsActive = true);
public sealed record SuspendBusinessRequest(string? Reason);
public sealed record BusinessSummaryDto(Guid Id, string Name, string OwnerName, string Email, string PhoneNumber, string Status, string? SuspensionReason,
    DateTimeOffset CreatedAtUtc, string? SubscriptionStatus, bool HasActiveAccess, DateTimeOffset? SubscriptionEndsUtc, int StaffCount, int InvoiceCount,
    bool IsComplimentary = false)
{
    public string Subtitle => $"{OwnerName} · {PhoneNumber} · {StaffCount} staff · {InvoiceCount} invoices";
    public string StatusDisplay => Status == "Suspended"
        ? "Suspended"
        : IsComplimentary ? "Complimentary · free, never expires"
        : HasActiveAccess ? $"Active · ends {(SubscriptionEndsUtc is { } e ? Fmt.DateOnly(e) : "never")}" : Fmt.Status(SubscriptionStatus ?? Status);
    public Color StatusColor => Status == "Suspended" ? Color.FromArgb("#C0392B") : HasActiveAccess ? Color.FromArgb("#18A999") : Color.FromArgb("#D99A32");
}
public sealed record AdminOverviewDto(int TotalBusinesses, int ActiveBusinesses, int PendingBusinesses, int SuspendedBusinesses, int ExpiringWithin30Days,
    decimal TotalRevenueCollected, int VerifiedPaymentsCount, string Currency, IReadOnlyList<PlanDto> Plans,
    IReadOnlyList<BusinessSummaryDto> Businesses, IReadOnlyList<SubscriptionPaymentDto> RecentPayments);

// ---------- Business admin ----------
public sealed record UpdateBusinessRequest(string Name, string OwnerName, string PhoneNumber, string? Address, string? BranchName,
    bool VatEnabled, decimal VatRatePercent, string InvoicePrefix, decimal? MaxAttendantDiscountPercent = null);
public sealed record CreateStaffRequest(string FullName, string Email, string? PhoneNumber, string Password, string Role);
public sealed record UpdateStaffRequest(string FullName, string? PhoneNumber, string Role, bool IsActive, string? NewPassword = null);

// ---------- Catalog ----------
public sealed record NamedItemDto(Guid Id, string Name, bool IsActive, int SortOrder)
{
    public string ActiveLabel => IsActive ? "Active ›" : "Hidden ›";
}
public sealed record PriceDto(Guid Id, Guid GarmentItemId, string GarmentName, Guid ServiceTypeId, string ServiceName, decimal UnitPrice, bool IsActive);
public sealed record CatalogDto(IReadOnlyList<NamedItemDto> Garments, IReadOnlyList<NamedItemDto> Services, IReadOnlyList<PriceDto> Prices, string Currency, decimal VatRatePercent);
public sealed record UpsertNamedItemRequest(string Name, bool IsActive = true);
public sealed record UpsertPriceRequest(Guid GarmentItemId, Guid ServiceTypeId, decimal UnitPrice, bool IsActive = true);

// ---------- Customers ----------
public sealed record CustomerDto(Guid Id, string FullName, string PhoneNumber, string? Email, string? Address, string? Notes, DateTimeOffset CreatedAtUtc);
/// <summary>A customer who still owes money.</summary>
public sealed record DebtorDto(Guid CustomerId, string FullName, string PhoneNumber, decimal Outstanding, int InvoicesOwing, DateTimeOffset OldestInvoiceAtUtc);
public sealed record UpsertCustomerRequest(string FullName, string PhoneNumber, string? Email = null, string? Address = null, string? Notes = null);

// ---------- Invoices ----------
public sealed record CreateInvoiceLineRequest(Guid GarmentItemId, Guid ServiceTypeId, decimal Quantity);
public sealed record CreateInvoiceRequest(Guid CustomerId, IReadOnlyList<CreateInvoiceLineRequest> Lines, decimal AmountPaid, string PaymentMethod,
    string? PaymentReference = null, DateTimeOffset? ExpectedReadyAtUtc = null, string? Notes = null,
    decimal? DiscountAmount = null, decimal? DiscountPercent = null, string? DiscountReason = null);
public sealed record RecordPaymentRequest(decimal Amount, string Method, string? Reference = null);
public sealed record ChangeStatusRequest(string Status, string? Note = null);
public sealed record CollectRequest(string Method, string? Reference = null);

public sealed record InvoiceLineDto(Guid Id, Guid GarmentItemId, string GarmentName, Guid ServiceTypeId, string ServiceName, string Description,
    decimal Quantity, decimal UnitPrice, decimal LineTotal)
{
    public string QtyPrice => $"{Quantity:0.##} × {Fmt.Money(UnitPrice)}";
    public string TotalDisplay => Fmt.Money(LineTotal);
}

public sealed record InvoicePaymentDto(Guid Id, decimal Amount, string Method, string? Reference, string ReceivedByName, DateTimeOffset PaidAtUtc)
{
    public string Title => $"{Fmt.Money(Amount)} · {Fmt.Status(Method)}";
    public string Subtitle => $"{Fmt.Date(PaidAtUtc)} · by {ReceivedByName}{(string.IsNullOrWhiteSpace(Reference) ? "" : $" · Ref {Reference}")}";
}

public sealed record StatusChangeDto(string? FromStatus, string ToStatus, string ChangedByName, DateTimeOffset ChangedAtUtc, string? Note)
{
    public string Title => Fmt.Status(ToStatus);
    public string Subtitle => $"{Fmt.Date(ChangedAtUtc)} · {ChangedByName}{(string.IsNullOrWhiteSpace(Note) ? "" : $" · {Note}")}";
}

public sealed record InvoiceSummaryDto(Guid Id, string InvoiceNumber, Guid CustomerId, string CustomerName, string CustomerPhone, DateTimeOffset CreatedAtUtc,
    decimal GrandTotal, decimal AmountPaid, decimal BalanceDue, string PaymentStatus, string Status, int ItemCount, decimal DiscountAmount = 0m,
    DateTimeOffset? ExpectedReadyAtUtc = null)
{
    /// <summary>Promised date has passed but the clothes are not ready yet.</summary>
    public bool IsOverdue => ExpectedReadyAtUtc is { } due && due < DateTimeOffset.UtcNow
                             && Status is not ("ReadyForCollection" or "Collected" or "Cancelled");
    public string Title => $"{InvoiceNumber} · {CustomerName}";
    public string Subtitle => $"{CustomerPhone} · {Fmt.Date(CreatedAtUtc)} · {ItemCount} item(s)"
                              + (IsOverdue ? $" · OVERDUE (due {Fmt.DateOnly(ExpectedReadyAtUtc!.Value)})" : "");
    public string StatusDisplay => Fmt.Status(Status);
    public string MoneyDisplay => BalanceDue > 0 ? $"Owes {Fmt.Money(BalanceDue)}" : $"Paid {Fmt.Money(GrandTotal)}";
    public Color MoneyColor => BalanceDue > 0 ? Color.FromArgb("#D99A32") : Color.FromArgb("#18A999");
}

public sealed record InvoiceDto(Guid Id, string InvoiceNumber, Guid CustomerId, string CustomerName, string CustomerPhone, string CreatedByName,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? ExpectedReadyAtUtc, string? Notes, decimal Subtotal, decimal VatRatePercent, decimal VatAmount,
    decimal GrandTotal, decimal AmountPaid, decimal BalanceDue, string PaymentStatus, string Status, DateTimeOffset StatusUpdatedAtUtc,
    DateTimeOffset? CollectedAtUtc, string Currency, IReadOnlyList<InvoiceLineDto> Lines, IReadOnlyList<InvoicePaymentDto> Payments,
    IReadOnlyList<StatusChangeDto> StatusHistory, decimal DiscountAmount = 0m, string? DiscountReason = null, decimal NetSales = 0m);

// ---------- Expenses ----------
public sealed record ExpenseDto(Guid Id, DateTimeOffset SpentAtUtc, string Category, string Description, decimal Amount,
    string Method, string? Reference, string RecordedByName)
{
    public string Title => $"{Category} · {Fmt.Money(Amount)}";
    public string Subtitle => $"{Fmt.DateOnly(SpentAtUtc)} · {Description} · {Fmt.Status(Method)}";
}
public sealed record UpsertExpenseRequest(DateTimeOffset? SpentAtUtc, string Category, string Description, decimal Amount, string Method, string? Reference = null);

// ---------- Reports ----------
public sealed record ReportInfoDto(string Key, int Number, string Title, string Description, string Period)
{
    public string Heading => $"{Number}. {Title}";
}
public sealed record ReportColumn(string Name, bool IsNumeric);
public sealed record ReportSummaryItem(string Label, string Value);
public sealed record ReportDto(string Key, string Title, string Period, string BusinessName, DateTimeOffset GeneratedAtUtc,
    IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, IReadOnlyList<ReportSummaryItem> Summary);
public sealed record TrendPoint(string Label, decimal Sales, decimal Collected);
public sealed record TopItem(string Name, decimal Quantity, decimal Revenue)
{
    public string Subtitle => $"{Quantity:0.##} pcs · {Fmt.Money(Revenue)}";
}
public sealed record DashboardDto(string Currency, decimal TodaySales, decimal TodayCollected, int TodayInvoices,
    decimal MonthSales, decimal MonthCollected, decimal MonthExpenses, decimal MonthNetProfit,
    decimal OutstandingTotal, int DebtorsCount, int OpenOrders, int ReadyForCollection,
    IReadOnlyList<TrendPoint> Last7Days, IReadOnlyList<TopItem> TopItemsThisMonth, IReadOnlyDictionary<string, int> OpenOrdersByStatus,
    int? SubscriptionDaysRemaining);

// ---------- Super admin maintenance ----------
public sealed record BackupFileInfo(string FileName, long SizeBytes, DateTimeOffset CreatedAtUtc)
{
    public string Subtitle => $"{Fmt.Date(CreatedAtUtc)} · {SizeBytes / 1024.0:0.#} KB";
}
public sealed record BackupListDto(string Directory, IReadOnlyList<BackupFileInfo> Files);

// ---------- Accounting ----------
public sealed record IncomeDto(Guid Id, DateTimeOffset ReceivedAtUtc, string Description, decimal Amount, string RecordedByName);
public sealed record UpsertIncomeRequest(DateTimeOffset? ReceivedAtUtc, string Description, decimal Amount);

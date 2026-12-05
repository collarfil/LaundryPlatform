using Laundry.Domain.Catalog;
using Laundry.Domain.Common;
using Laundry.Domain.Customers;
using Laundry.Domain.Expenses;
using Laundry.Domain.Invoices;
using Laundry.Domain.Tenancy;

namespace Laundry.Api.Contracts;

// ---------- Auth & session ----------
public sealed record RegisterBusinessRequest(string BusinessName, string OwnerFullName, string PhoneNumber, string Email, string Password);
public sealed record LoginRequest(string Email, string Password, string? Code = null);
public sealed record TotpSetupDto(string Secret, string OtpAuthUri);
public sealed record TotpCodeRequest(string Code);
public sealed record AuditEventDto(DateTimeOffset AtUtc, string UserName, string Action, string Details, string? IpAddress, Guid? TenantId, string? DeviceId = null);
public sealed record OwnerStatusDto(bool Registered, bool SetupKeyRequired, bool Blocked);
public sealed record OwnerRegisterRequest(string FullName, string Email, string Password, string? SetupKey);
public sealed record BlockedClientDto(Guid Id, string? DeviceId, string? IpAddress, string Reason, DateTimeOffset BlockedAtUtc, DateTimeOffset? BlockedUntilUtc);
public sealed record AuthResponse(string Token, DateTimeOffset ExpiresAtUtc, SessionDto Session);
public sealed record SessionDto(UserDto User, BusinessDto? Business, SubscriptionStatusDto? Subscription);

public sealed record UserDto(Guid Id, string FullName, string Email, string? PhoneNumber, UserRole Role, bool IsActive, Guid? TenantId, DateTimeOffset CreatedAtUtc, DateTimeOffset? LastLoginAtUtc);

public sealed record BusinessDto(
    Guid Id, string Name, string OwnerName, string Email, string PhoneNumber, string? Address, string? BranchName,
    string Currency, bool VatEnabled, decimal VatRatePercent, string InvoicePrefix, BusinessStatus Status, string? SuspensionReason,
    decimal MaxAttendantDiscountPercent);

public sealed record SubscriptionStatusDto(
    SubscriptionStatus Status, bool HasActiveAccess, DateTimeOffset? CurrentPeriodStartUtc, DateTimeOffset? CurrentPeriodEndUtc,
    string? PlanCode, string? PlanName, int? DaysRemaining);

// ---------- Subscriptions ----------
public sealed record PlanDto(Guid Id, string Code, string Name, int DurationInYears, decimal YearlyPrice, string Currency, bool IsActive, DateTimeOffset UpdatedAtUtc);
public sealed record CheckoutRequest(string PlanCode, string Provider, string? PromoCode = null);
public sealed record QuoteRequest(string PlanCode, string? PromoCode);
public sealed record QuoteDto(string PlanCode, string PlanName, decimal OriginalPrice, decimal Discount, decimal FinalPrice, string Currency,
    string? PromoCode, string? PromoDescription, string? PromoError);
public sealed record VerifyPaymentRequest(string PaymentReference);
public sealed record SubscriptionPaymentDto(
    Guid Id, Guid TenantId, string? BusinessName, string Provider, string PaymentReference, decimal ExpectedAmount, decimal? VerifiedAmount,
    string Currency, bool IsVerifiedAndPaid, string? FailureReason, DateTimeOffset CreatedAtUtc, DateTimeOffset? VerifiedAtUtc,
    string? PromoCode, decimal DiscountAmount);

// ---------- Super admin ----------
public sealed record UpdatePlanRequest(decimal YearlyPriceAmount, string? Currency = "NGN", string? Name = null, int? DurationInYears = 1, bool? IsActive = true);
public sealed record SuspendBusinessRequest(string? Reason);
public sealed record BusinessSummaryDto(
    Guid Id, string Name, string OwnerName, string Email, string PhoneNumber, BusinessStatus Status, string? SuspensionReason,
    DateTimeOffset CreatedAtUtc, SubscriptionStatus? SubscriptionStatus, bool HasActiveAccess, DateTimeOffset? SubscriptionEndsUtc,
    int StaffCount, int InvoiceCount, bool IsComplimentary);
public sealed record ComplimentaryAccessRequest(bool Enabled);
public sealed record PromoCodeDto(Guid Id, string Code, string Description, DiscountType DiscountType, decimal Value,
    DateTimeOffset? ValidFromUtc, DateTimeOffset? ValidUntilUtc, int? MaxRedemptions, int RedemptionCount, bool IsActive, string? NotUsableReason);
public sealed record UpsertPromoCodeRequest(string Code, string? Description, DiscountType DiscountType, decimal Value,
    DateTimeOffset? ValidFromUtc = null, DateTimeOffset? ValidUntilUtc = null, int? MaxRedemptions = null, bool IsActive = true);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record AdminOverviewDto(
    int TotalBusinesses, int ActiveBusinesses, int PendingBusinesses, int SuspendedBusinesses, int ExpiringWithin30Days,
    decimal TotalRevenueCollected, int VerifiedPaymentsCount, string Currency,
    IReadOnlyList<PlanDto> Plans, IReadOnlyList<BusinessSummaryDto> Businesses, IReadOnlyList<SubscriptionPaymentDto> RecentPayments);

// ---------- Business admin ----------
public sealed record UpdateBusinessRequest(
    string Name, string OwnerName, string PhoneNumber, string? Address, string? BranchName,
    bool VatEnabled, decimal VatRatePercent, string InvoicePrefix, decimal? MaxAttendantDiscountPercent = null);
public sealed record CreateStaffRequest(string FullName, string Email, string? PhoneNumber, string Password, UserRole Role = UserRole.Attendant);
public sealed record UpdateStaffRequest(string FullName, string? PhoneNumber, UserRole Role, bool IsActive, string? NewPassword = null);

// ---------- Catalog ----------
public sealed record NamedItemDto(Guid Id, string Name, bool IsActive, int SortOrder);
public sealed record PriceDto(Guid Id, Guid GarmentItemId, string GarmentName, Guid ServiceTypeId, string ServiceName, decimal UnitPrice, bool IsActive);
public sealed record CatalogDto(IReadOnlyList<NamedItemDto> Garments, IReadOnlyList<NamedItemDto> Services, IReadOnlyList<PriceDto> Prices, string Currency, decimal VatRatePercent);
public sealed record UpsertNamedItemRequest(string Name, bool IsActive = true);
public sealed record UpsertPriceRequest(Guid GarmentItemId, Guid ServiceTypeId, decimal UnitPrice, bool IsActive = true);

// ---------- Customers ----------
public sealed record CustomerDto(Guid Id, string FullName, string PhoneNumber, string? Email, string? Address, string? Notes, DateTimeOffset CreatedAtUtc);

/// <summary>A customer who still owes money on uncancelled invoices.</summary>
public sealed record DebtorDto(Guid CustomerId, string FullName, string PhoneNumber, decimal Outstanding, int InvoicesOwing, DateTimeOffset OldestInvoiceAtUtc);
public sealed record UpsertCustomerRequest(string FullName, string PhoneNumber, string? Email = null, string? Address = null, string? Notes = null);

// ---------- Invoices ----------
public sealed record CreateInvoiceLineRequest(Guid GarmentItemId, Guid ServiceTypeId, decimal Quantity);
public sealed record CreateInvoiceRequest(
    Guid CustomerId,
    IReadOnlyList<CreateInvoiceLineRequest> Lines,
    decimal AmountPaid = 0m,
    decimal? DiscountAmount = null,
    decimal? DiscountPercent = null,
    string? DiscountReason = null,
    PaymentMethod PaymentMethod = PaymentMethod.Cash,
    string? PaymentReference = null,
    DateTimeOffset? ExpectedReadyAtUtc = null,
    string? Notes = null);
public sealed record RecordPaymentRequest(decimal Amount, PaymentMethod Method = PaymentMethod.Cash, string? Reference = null);
public sealed record ChangeStatusRequest(OrderStatus Status, string? Note = null);
public sealed record CollectRequest(PaymentMethod Method = PaymentMethod.Cash, string? Reference = null);

public sealed record InvoiceLineDto(Guid Id, Guid GarmentItemId, string GarmentName, Guid ServiceTypeId, string ServiceName, string Description, decimal Quantity, decimal UnitPrice, decimal LineTotal);
public sealed record InvoicePaymentDto(Guid Id, decimal Amount, PaymentMethod Method, string? Reference, string ReceivedByName, DateTimeOffset PaidAtUtc);
public sealed record StatusChangeDto(OrderStatus? FromStatus, OrderStatus ToStatus, string ChangedByName, DateTimeOffset ChangedAtUtc, string? Note);

public sealed record InvoiceSummaryDto(
    Guid Id, string InvoiceNumber, Guid CustomerId, string CustomerName, string CustomerPhone, DateTimeOffset CreatedAtUtc,
    decimal GrandTotal, decimal AmountPaid, decimal BalanceDue, PaymentStatus PaymentStatus, OrderStatus Status, int ItemCount,
    decimal DiscountAmount, DateTimeOffset? ExpectedReadyAtUtc = null);

public sealed record InvoiceDto(
    Guid Id, string InvoiceNumber, Guid CustomerId, string CustomerName, string CustomerPhone,
    string CreatedByName, DateTimeOffset CreatedAtUtc, DateTimeOffset? ExpectedReadyAtUtc, string? Notes,
    decimal Subtotal, decimal VatRatePercent, decimal VatAmount, decimal GrandTotal, decimal AmountPaid, decimal BalanceDue,
    PaymentStatus PaymentStatus, OrderStatus Status, DateTimeOffset StatusUpdatedAtUtc, DateTimeOffset? CollectedAtUtc,
    string Currency,
    IReadOnlyList<InvoiceLineDto> Lines, IReadOnlyList<InvoicePaymentDto> Payments, IReadOnlyList<StatusChangeDto> StatusHistory,
    decimal DiscountAmount, string? DiscountReason, decimal NetSales);

public static class Mappers
{
    public static UserDto ToDto(this AppUser u) =>
        new(u.Id, u.FullName, u.Username, u.PhoneNumber, u.Role, u.IsActive, u.TenantId, u.CreatedAtUtc, u.LastLoginAtUtc);

    public static BusinessDto ToDto(this Business b) =>
        new(b.Id, b.Name, b.OwnerName, b.Email, b.PhoneNumber, b.Address, b.BranchName, b.Currency,
            b.VatEnabled, b.VatRatePercent, b.InvoicePrefix, b.Status, b.SuspensionReason, b.MaxAttendantDiscountPercent);

    public static SubscriptionStatusDto ToDto(this TenantSubscription s, SubscriptionPlan? plan, DateTimeOffset now)
    {
        // Complimentary access never ends: no end date, no countdown, no renewal reminders.
        if (s.IsLifetimeFree)
            return new(SubscriptionStatus.LifetimeFree, true, s.CurrentPeriodStartUtc, null, plan?.Code, plan?.Name, null);

        var active = s.HasActiveAccess(now);
        var status = s.Status == SubscriptionStatus.Active && !active ? SubscriptionStatus.Expired : s.Status;
        int? days = s.CurrentPeriodEndUtc is { } end ? Math.Max(0, (int)Math.Ceiling((end - now).TotalDays)) : null;
        return new(status, active, s.CurrentPeriodStartUtc, s.CurrentPeriodEndUtc, plan?.Code, plan?.Name, days);
    }

    public static PlanDto ToDto(this SubscriptionPlan p) =>
        new(p.Id, p.Code, p.Name, p.DurationInYears, p.YearlyPrice.Amount, p.YearlyPrice.Currency, p.IsActive, p.UpdatedAtUtc);

    public static SubscriptionPaymentDto ToDto(this SubscriptionPayment p, string? businessName = null) =>
        new(p.Id, p.TenantId, businessName, p.Provider, p.PaymentReference, p.ExpectedAmount.Amount, p.VerifiedAmount?.Amount,
            p.ExpectedAmount.Currency, p.IsVerifiedAndPaid, p.FailureReason, p.CreatedAtUtc, p.VerifiedAtUtc, p.PromoCode, p.DiscountAmount);

    public static PromoCodeDto ToDto(this PromoCode p, DateTimeOffset now) =>
        new(p.Id, p.Code, p.Description, p.DiscountType, p.Value, p.ValidFromUtc, p.ValidUntilUtc, p.MaxRedemptions,
            p.RedemptionCount, p.IsActive, p.WhyNotUsable(now));

    public static NamedItemDto ToDto(this GarmentItem g) => new(g.Id, g.Name, g.IsActive, g.SortOrder);
    public static NamedItemDto ToDto(this ServiceType s) => new(s.Id, s.Name, s.IsActive, s.SortOrder);

    public static CustomerDto ToDto(this Customer c) =>
        new(c.Id, c.FullName, c.PhoneNumber, c.Email, c.Address, c.Notes, c.CreatedAtUtc);

    public static InvoiceSummaryDto ToSummaryDto(this Invoice i) =>
        new(i.Id, i.InvoiceNumber, i.CustomerId, i.CustomerName, i.CustomerPhone, i.CreatedAtUtc,
            i.GrandTotal, i.AmountPaid, i.BalanceDue, i.PaymentStatus, i.Status, i.Lines.Count, i.DiscountAmount, i.ExpectedReadyAtUtc);

    public static InvoiceDto ToDto(this Invoice i, string currency) =>
        new(i.Id, i.InvoiceNumber, i.CustomerId, i.CustomerName, i.CustomerPhone, i.CreatedByName, i.CreatedAtUtc,
            i.ExpectedReadyAtUtc, i.Notes, i.Subtotal, i.VatRatePercent, i.VatAmount, i.GrandTotal, i.AmountPaid, i.BalanceDue,
            i.PaymentStatus, i.Status, i.StatusUpdatedAtUtc, i.CollectedAtUtc, currency,
            i.Lines.Select(l => new InvoiceLineDto(l.Id, l.GarmentItemId, l.GarmentName, l.ServiceTypeId, l.ServiceName,
                l.Description, l.Quantity, l.UnitPrice, l.LineTotal)).ToList(),
            i.Payments.OrderBy(p => p.PaidAtUtc)
                .Select(p => new InvoicePaymentDto(p.Id, p.Amount, p.Method, p.Reference, p.ReceivedByName, p.PaidAtUtc)).ToList(),
            i.StatusHistory.OrderBy(s => s.ChangedAtUtc)
                .Select(s => new StatusChangeDto(s.FromStatus, s.ToStatus, s.ChangedByName, s.ChangedAtUtc, s.Note)).ToList(),
            i.DiscountAmount, i.DiscountReason, i.NetSales);
}

// ---------- Expenses (phase 4) ----------
public sealed record ExpenseDto(Guid Id, DateTimeOffset SpentAtUtc, string Category, string Description, decimal Amount,
    PaymentMethod Method, string? Reference, string RecordedByName);
public sealed record UpsertExpenseRequest(DateTimeOffset? SpentAtUtc, string Category, string Description, decimal Amount,
    PaymentMethod Method = PaymentMethod.Cash, string? Reference = null);

// ---------- Reports (phase 5) ----------
public enum ReportPeriodKind { None, Day, Month, Year, Range, Customer }
public sealed record ReportInfoDto(string Key, int Number, string Title, string Description, ReportPeriodKind Period);
public sealed record ReportColumn(string Name, bool IsNumeric = false);
public sealed record ReportSummaryItem(string Label, string Value);
public sealed record ReportDto(string Key, string Title, string Period, string BusinessName, DateTimeOffset GeneratedAtUtc,
    IReadOnlyList<ReportColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows, IReadOnlyList<ReportSummaryItem> Summary);
public sealed record TrendPoint(string Label, decimal Sales, decimal Collected);
public sealed record TopItem(string Name, decimal Quantity, decimal Revenue);
public sealed record DashboardDto(
    string Currency, decimal TodaySales, decimal TodayCollected, int TodayInvoices,
    decimal MonthSales, decimal MonthCollected, decimal MonthExpenses, decimal MonthNetProfit,
    decimal OutstandingTotal, int DebtorsCount, int OpenOrders, int ReadyForCollection,
    IReadOnlyList<TrendPoint> Last7Days, IReadOnlyList<TopItem> TopItemsThisMonth, IReadOnlyDictionary<string, int> OpenOrdersByStatus,
    int? SubscriptionDaysRemaining);

// ---------- Accounting: other income ----------
public sealed record IncomeDto(Guid Id, DateTimeOffset ReceivedAtUtc, string Description, decimal Amount, string RecordedByName);
public sealed record UpsertIncomeRequest(DateTimeOffset? ReceivedAtUtc, string Description, decimal Amount);

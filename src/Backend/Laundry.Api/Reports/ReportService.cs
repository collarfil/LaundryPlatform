using System.Globalization;
using Laundry.Api.Contracts;
using Laundry.Domain.Common;
using Laundry.Domain.Invoices;
using Laundry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Laundry.Api.Reports;

/// <summary>Converts Nigerian local dates (WAT, UTC+1) into UTC ranges for querying.</summary>
public static class ReportPeriod
{
    public static readonly TimeSpan Wat = TimeSpan.FromHours(1);

    public static DateOnly Today => DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(Wat).DateTime);

    /// <summary>Inclusive local dates → [fromUtc, toUtcExclusive).</summary>
    public static (DateTimeOffset FromUtc, DateTimeOffset ToUtc) ToUtcRange(DateOnly from, DateOnly to)
    {
        if (to < from) (from, to) = (to, from);
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), Wat);
        var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), Wat);
        return (start.ToUniversalTime(), end.ToUniversalTime());
    }

    public static DateOnly LocalDate(DateTimeOffset utc) => DateOnly.FromDateTime(utc.ToOffset(Wat).DateTime);
    public static string LocalTime(DateTimeOffset utc) => utc.ToOffset(Wat).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>Builds the 15 business reports. All money is in the business currency; dates are WAT.</summary>
public sealed class ReportService(LaundryDbContext db)
{
    private static readonly CultureInfo Ng = CultureInfo.GetCultureInfo("en-NG");

    public static readonly IReadOnlyList<ReportInfoDto> Catalog =
    [
        new("daily-transactions", 1, "Daily Transaction Report", "Every invoice and payment recorded on a day.", ReportPeriodKind.Day),
        new("daily-sales", 2, "Daily Sales Report", "Invoices raised on a day with totals, VAT, paid and balance.", ReportPeriodKind.Day),
        new("monthly-sales", 3, "Monthly Sales Report", "Day-by-day sales and collections for a month.", ReportPeriodKind.Month),
        new("annual-sales", 4, "Annual Sales Report", "Month-by-month sales and collections for a year.", ReportPeriodKind.Year),
        new("payment-collection", 5, "Payment Collection Report", "All payments received, by method.", ReportPeriodKind.Range),
        new("debtors", 6, "Outstanding Balances / Debtors", "Customers who still owe money, oldest first.", ReportPeriodKind.None),
        new("customer-history", 7, "Customer Transaction History", "All invoices and payments for one customer.", ReportPeriodKind.Customer),
        new("order-status", 8, "Laundry Order Status Report", "Orders still in the shop and how long they have been there.", ReportPeriodKind.None),
        new("items-services", 9, "Items & Services Sales Report", "Quantity and revenue per garment and service.", ReportPeriodKind.Range),
        new("cashiers", 10, "Attendant / Cashier Report", "Invoices raised and money collected per staff member.", ReportPeriodKind.Range),
        new("expenses", 11, "Expenses Report", "Money spent, by category.", ReportPeriodKind.Range),
        new("profit-loss", 12, "Profit & Loss Report", "Sales (excl. VAT) minus expenses, plus cash position.", ReportPeriodKind.Range),
        new("vat", 13, "VAT / Tax Report", "Taxable sales and VAT charged.", ReportPeriodKind.Range),
        new("subscription", 14, "Subscription Report", "Your platform subscription status and payment history.", ReportPeriodKind.None),
        new("income-expenditure", 16, "Income & Expenditure Statement", "All income and expenses with S/N, date and amount, and the profit or loss for the period. Choose Today, This Week, This Month, This Year or any dates.", ReportPeriodKind.Range),
        new("dashboard", 15, "Business Performance Dashboard", "Today, this month, debtors, open orders and top items.", ReportPeriodKind.None)
    ];

    private string _currency = "NGN";
    private string _businessName = "";
    private Guid _tenantId;

    public async Task<ReportDto?> BuildAsync(string key, Guid tenantId, DateOnly? from, DateOnly? to, Guid? customerId, CancellationToken ct)
    {
        _tenantId = tenantId;
        var business = await db.Businesses.AsNoTracking().FirstAsync(b => b.Id == tenantId, ct);
        _currency = business.Currency;
        _businessName = business.Name;

        var f = from ?? ReportPeriod.Today;
        var t = to ?? f;
        if (t < f) (f, t) = (t, f);
        // Keeps one tenant from running very expensive queries: at most ~13 months per report.
        if (t.DayNumber - f.DayNumber > 400)
            throw new InvalidOperationException("Choose a period of at most 13 months for this report.");
        if (f.Year < 2000 || t.Year > 2100)
            throw new InvalidOperationException("Choose a valid date range.");

        return key switch
        {
            "daily-transactions" => await DailyTransactionsAsync(f, ct),
            "daily-sales" => await DailySalesAsync(f, ct),
            "monthly-sales" => await MonthlySalesAsync(new DateOnly(f.Year, f.Month, 1), ct),
            "annual-sales" => await AnnualSalesAsync(f.Year, ct),
            "payment-collection" => await PaymentCollectionAsync(f, t, ct),
            "debtors" => await DebtorsAsync(ct),
            "customer-history" => customerId is { } cid ? await CustomerHistoryAsync(cid, ct) : null,
            "order-status" => await OrderStatusAsync(ct),
            "items-services" => await ItemsServicesAsync(f, t, ct),
            "cashiers" => await CashiersAsync(f, t, ct),
            "expenses" => await ExpensesAsync(f, t, ct),
            "profit-loss" => await ProfitLossAsync(f, t, ct),
            "vat" => await VatAsync(f, t, ct),
            "subscription" => await SubscriptionAsync(ct),
            "income-expenditure" => await IncomeExpenditureAsync(f, t, ct),
            _ => null
        };
    }

    // ------------------------------------------------------------------ 1
    private async Task<ReportDto> DailyTransactionsAsync(DateOnly day, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(day, day);
        var invoices = await InvoicesCreatedAsync(fromUtc, toUtc, includeCancelled: true, ct: ct);
        var payments = await PaymentsAsync(fromUtc, toUtc, ct);
        var invoiceNo = await InvoiceNumbersAsync(payments.Select(p => p.InvoiceId), ct);

        var rows = invoices.Select(i => (At: i.CreatedAtUtc, Row: R(Time(i.CreatedAtUtc), "Invoice", i.InvoiceNumber, i.CustomerName,
                i.Status == OrderStatus.Cancelled ? "Cancelled" : "-", M(i.GrandTotal), i.CreatedByName)))
            .Concat(payments.Select(p => (At: p.PaidAtUtc, Row: R(Time(p.PaidAtUtc), "Payment", invoiceNo.GetValueOrDefault(p.InvoiceId).Number ?? "-",
                invoiceNo.GetValueOrDefault(p.InvoiceId).Customer ?? "-", Method(p.Method), M(p.Amount), p.ReceivedByName))))
            .OrderBy(x => x.At).Select(x => x.Row).ToList();

        var live = invoices.Where(i => i.Status != OrderStatus.Cancelled).ToList();
        var summary = new List<ReportSummaryItem>
        {
            S("Invoices raised", live.Count.ToString(Ng)),
            S("Value of invoices", M(live.Sum(i => i.GrandTotal))),
            S("Payments received", payments.Count.ToString(Ng)),
            S("Cash collected (all methods)", M(payments.Sum(p => p.Amount)))
        };
        summary.AddRange(ByMethod(payments));

        return Report("daily-transactions", day.ToString("dddd dd MMMM yyyy", Ng),
            [C("Time"), C("Type"), C("Invoice"), C("Customer"), C("Method / Note"), C("Amount", true), C("By")], rows, summary);
    }

    // ------------------------------------------------------------------ 2
    private async Task<ReportDto> DailySalesAsync(DateOnly day, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(day, day);
        var invoices = await InvoicesCreatedAsync(fromUtc, toUtc, ct: ct);
        var rows = invoices.Select(i => R(i.InvoiceNumber, i.CustomerName, Num(i.Lines.Sum(l => l.Quantity)), M(i.Subtotal), M(i.DiscountAmount), M(i.VatAmount),
            M(i.GrandTotal), M(i.AmountPaid), M(i.BalanceDue), Pretty(i.PaymentStatus))).ToList();

        return Report("daily-sales", day.ToString("dddd dd MMMM yyyy", Ng),
            [C("Invoice"), C("Customer"), C("Pieces", true), C("Subtotal", true), C("Discount", true), C("VAT", true), C("Total", true), C("Paid", true), C("Balance", true), C("Payment")],
            rows,
            [
                S("Invoices", invoices.Count.ToString(Ng)),
                S("Subtotal", M(invoices.Sum(i => i.Subtotal))),
                S("Discounts given", M(invoices.Sum(i => i.DiscountAmount))),
                S("VAT", M(invoices.Sum(i => i.VatAmount))),
                S("Gross sales", M(invoices.Sum(i => i.GrandTotal))),
                S("Paid so far", M(invoices.Sum(i => i.AmountPaid))),
                S("Still owed on these invoices", M(invoices.Sum(i => i.BalanceDue)))
            ]);
    }

    // ------------------------------------------------------------------ 3
    private async Task<ReportDto> MonthlySalesAsync(DateOnly firstDay, CancellationToken ct)
    {
        var lastDay = firstDay.AddMonths(1).AddDays(-1);
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(firstDay, lastDay);
        var invoices = await InvoicesCreatedAsync(fromUtc, toUtc, ct: ct);
        var payments = await PaymentsAsync(fromUtc, toUtc, ct);

        var rows = new List<IReadOnlyList<string>>();
        for (var d = firstDay; d <= lastDay; d = d.AddDays(1))
        {
            var di = invoices.Where(i => ReportPeriod.LocalDate(i.CreatedAtUtc) == d).ToList();
            var dp = payments.Where(p => ReportPeriod.LocalDate(p.PaidAtUtc) == d).ToList();
            if (di.Count == 0 && dp.Count == 0) continue;
            rows.Add(R(d.ToString("ddd dd/MM", Ng), di.Count.ToString(Ng), M(di.Sum(i => i.NetSales)), M(di.Sum(i => i.VatAmount)),
                M(di.Sum(i => i.GrandTotal)), M(dp.Sum(p => p.Amount))));
        }

        return Report("monthly-sales", firstDay.ToString("MMMM yyyy", Ng),
            [C("Day"), C("Invoices", true), C("Net sales", true), C("VAT", true), C("Gross sales", true), C("Collected", true)], rows,
            SalesSummary(invoices, payments));
    }

    // ------------------------------------------------------------------ 4
    private async Task<ReportDto> AnnualSalesAsync(int year, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
        var invoices = await InvoicesCreatedAsync(fromUtc, toUtc, ct: ct);
        var payments = await PaymentsAsync(fromUtc, toUtc, ct);

        var rows = Enumerable.Range(1, 12).Select(m =>
        {
            var mi = invoices.Where(i => ReportPeriod.LocalDate(i.CreatedAtUtc).Month == m).ToList();
            var mp = payments.Where(p => ReportPeriod.LocalDate(p.PaidAtUtc).Month == m).ToList();
            return R(new DateOnly(year, m, 1).ToString("MMMM", Ng), mi.Count.ToString(Ng), M(mi.Sum(i => i.NetSales)),
                M(mi.Sum(i => i.VatAmount)), M(mi.Sum(i => i.GrandTotal)), M(mp.Sum(p => p.Amount)));
        }).ToList();

        return Report("annual-sales", year.ToString(Ng),
            [C("Month"), C("Invoices", true), C("Net sales", true), C("VAT", true), C("Gross sales", true), C("Collected", true)], rows,
            SalesSummary(invoices, payments));
    }

    // ------------------------------------------------------------------ 5
    private async Task<ReportDto> PaymentCollectionAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from, to);
        var payments = await PaymentsAsync(fromUtc, toUtc, ct);
        var inv = await InvoiceNumbersAsync(payments.Select(p => p.InvoiceId), ct);

        var rows = payments.OrderBy(p => p.PaidAtUtc).Select(p => R(Time(p.PaidAtUtc), inv.GetValueOrDefault(p.InvoiceId).Number ?? "-",
            inv.GetValueOrDefault(p.InvoiceId).Customer ?? "-", Method(p.Method), p.Reference ?? "", M(p.Amount), p.ReceivedByName)).ToList();

        var summary = new List<ReportSummaryItem> { S("Payments", payments.Count.ToString(Ng)), S("Total collected", M(payments.Sum(p => p.Amount))) };
        summary.AddRange(ByMethod(payments));
        return Report("payment-collection", Range(from, to),
            [C("Date"), C("Invoice"), C("Customer"), C("Method"), C("Reference"), C("Amount", true), C("Received by")], rows, summary);
    }

    // ------------------------------------------------------------------ 6
    private async Task<ReportDto> DebtorsAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var owing = await db.Invoices.AsNoTracking()
            .Where(i => i.BalanceDue > 0 && i.Status != OrderStatus.Cancelled)
            .OrderBy(i => i.CreatedAtUtc).ToListAsync(ct);

        var rows = owing.Select(i => R(i.CustomerName, i.CustomerPhone, i.InvoiceNumber, ReportPeriod.LocalDate(i.CreatedAtUtc).ToString("dd/MM/yyyy", Ng),
            M(i.GrandTotal), M(i.AmountPaid), M(i.BalanceDue), ((int)(now - i.CreatedAtUtc).TotalDays).ToString(Ng), Pretty(i.Status))).ToList();

        return Report("debtors", $"As at {ReportPeriod.LocalTime(now)}",
            [C("Customer"), C("Phone"), C("Invoice"), C("Date"), C("Total", true), C("Paid", true), C("Balance", true), C("Days", true), C("Order status")],
            rows,
            [
                S("Total outstanding", M(owing.Sum(i => i.BalanceDue))),
                S("Customers owing", owing.Select(i => i.CustomerId).Distinct().Count().ToString(Ng)),
                S("Invoices with balance", owing.Count.ToString(Ng)),
                S("Owing more than 30 days", M(owing.Where(i => (now - i.CreatedAtUtc).TotalDays > 30).Sum(i => i.BalanceDue)))
            ]);
    }

    // ------------------------------------------------------------------ 7
    private async Task<ReportDto?> CustomerHistoryAsync(Guid customerId, CancellationToken ct)
    {
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId, ct);
        if (customer is null) return null;

        var invoices = await db.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Payments)
            .Where(i => i.CustomerId == customerId).OrderBy(i => i.CreatedAtUtc).AsSplitQuery().ToListAsync(ct);

        var rows = new List<IReadOnlyList<string>>();
        foreach (var i in invoices)
        {
            rows.Add(R(Time(i.CreatedAtUtc), "Invoice", i.InvoiceNumber, string.Join(", ", i.Lines.Select(l => $"{l.Quantity:0.##} {l.GarmentName}")),
                M(i.GrandTotal), Pretty(i.Status)));
            rows.AddRange(i.Payments.OrderBy(p => p.PaidAtUtc).Select(p =>
                R(Time(p.PaidAtUtc), "Payment", i.InvoiceNumber, Method(p.Method), M(p.Amount), "")));
        }

        var live = invoices.Where(i => i.Status != OrderStatus.Cancelled).ToList();
        return Report("customer-history", $"{customer.FullName} · {customer.PhoneNumber}",
            [C("Date"), C("Type"), C("Invoice"), C("Details"), C("Amount", true), C("Status")], rows,
            [
                S("Visits / invoices", live.Count.ToString(Ng)),
                S("Total billed", M(live.Sum(i => i.GrandTotal))),
                S("Total paid", M(live.Sum(i => i.AmountPaid))),
                S("Currently owing", M(live.Sum(i => i.BalanceDue))),
                S("Customer since", ReportPeriod.LocalDate(customer.CreatedAtUtc).ToString("dd/MM/yyyy", Ng))
            ]);
    }

    // ------------------------------------------------------------------ 8
    private async Task<ReportDto> OrderStatusAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var open = await db.Invoices.AsNoTracking()
            .Where(i => i.Status != OrderStatus.Collected && i.Status != OrderStatus.Cancelled)
            .OrderBy(i => i.Status).ThenBy(i => i.CreatedAtUtc).ToListAsync(ct);

        var rows = open.Select(i => R(i.InvoiceNumber, i.CustomerName, i.CustomerPhone, ReportPeriod.LocalDate(i.CreatedAtUtc).ToString("dd/MM/yyyy", Ng),
            ((int)(now - i.CreatedAtUtc).TotalDays).ToString(Ng), Pretty(i.Status), M(i.BalanceDue))).ToList();

        var summary = Enum.GetValues<OrderStatus>()
            .Where(s => s is not OrderStatus.Collected and not OrderStatus.Cancelled)
            .Select(s => S(Pretty(s), open.Count(i => i.Status == s).ToString(Ng))).ToList();
        summary.Insert(0, S("Orders in the shop", open.Count.ToString(Ng)));
        summary.Add(S("Waiting more than 7 days", open.Count(i => (now - i.CreatedAtUtc).TotalDays > 7).ToString(Ng)));

        return Report("order-status", $"As at {ReportPeriod.LocalTime(now)}",
            [C("Invoice"), C("Customer"), C("Phone"), C("Received"), C("Days", true), C("Status"), C("Balance", true)], rows, summary);
    }

    // ------------------------------------------------------------------ 9
    private async Task<ReportDto> ItemsServicesAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from, to);
        var invoices = await InvoicesCreatedAsync(fromUtc, toUtc, ct: ct);
        var lines = invoices.SelectMany(i => i.Lines)
            .GroupBy(l => (l.GarmentName, l.ServiceName))
            .Select(g => (g.Key.GarmentName, g.Key.ServiceName, Qty: g.Sum(l => l.Quantity), Revenue: g.Sum(l => l.LineTotal)))
            .OrderByDescending(x => x.Revenue).ToList();

        var totalRevenue = lines.Sum(x => x.Revenue);
        var rows = lines.Select(x => R(x.GarmentName, x.ServiceName, Num(x.Qty), M(x.Revenue),
            totalRevenue == 0 ? "0%" : $"{x.Revenue / totalRevenue:P0}")).ToList();

        var byService = lines.GroupBy(x => x.ServiceName).OrderByDescending(g => g.Sum(x => x.Revenue))
            .Select(g => S($"{g.Key}", $"{Num(g.Sum(x => x.Qty))} pcs · {M(g.Sum(x => x.Revenue))}"));
        return Report("items-services", Range(from, to),
            [C("Item"), C("Service"), C("Qty", true), C("Revenue (excl. VAT)", true), C("Share", true)], rows,
            new[] { S("Pieces processed", Num(lines.Sum(x => x.Qty))), S("Revenue (excl. VAT)", M(totalRevenue)) }.Concat(byService).ToList());
    }

    // ------------------------------------------------------------------ 10
    private async Task<ReportDto> CashiersAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from, to);
        var invoices = await InvoicesCreatedAsync(fromUtc, toUtc, ct: ct);
        var payments = await PaymentsAsync(fromUtc, toUtc, ct);

        var staff = invoices.Select(i => (i.CreatedByUserId, i.CreatedByName))
            .Concat(payments.Select(p => (CreatedByUserId: p.ReceivedByUserId, CreatedByName: p.ReceivedByName)))
            .GroupBy(x => x.CreatedByUserId).Select(g => (Id: g.Key, Name: g.First().CreatedByName));

        var rows = staff.Select(s =>
        {
            var si = invoices.Where(i => i.CreatedByUserId == s.Id).ToList();
            var sp = payments.Where(p => p.ReceivedByUserId == s.Id).ToList();
            return (Total: sp.Sum(p => p.Amount), Row: R(s.Name, si.Count.ToString(Ng), M(si.Sum(i => i.GrandTotal)), sp.Count.ToString(Ng),
                M(sp.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount)), M(sp.Sum(p => p.Amount))));
        }).OrderByDescending(x => x.Total).Select(x => x.Row).ToList();

        return Report("cashiers", Range(from, to),
            [C("Staff"), C("Invoices", true), C("Invoice value", true), C("Payments", true), C("Cash taken", true), C("Total collected", true)], rows,
            [S("Total invoiced", M(invoices.Sum(i => i.GrandTotal))), S("Total collected", M(payments.Sum(p => p.Amount))),
             S("Cash to account for", M(payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount)))]);
    }

    // ------------------------------------------------------------------ 11
    private async Task<ReportDto> ExpensesAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from, to);
        var expenses = await db.Expenses.AsNoTracking().Where(e => e.SpentAtUtc >= fromUtc && e.SpentAtUtc < toUtc)
            .OrderBy(e => e.SpentAtUtc).ToListAsync(ct);

        var rows = expenses.Select(e => R(ReportPeriod.LocalDate(e.SpentAtUtc).ToString("dd/MM/yyyy", Ng), e.Category, e.Description,
            Method(e.Method), M(e.Amount), e.RecordedByName)).ToList();
        var summary = new List<ReportSummaryItem> { S("Total expenses", M(expenses.Sum(e => e.Amount))), S("Entries", expenses.Count.ToString(Ng)) };
        summary.AddRange(expenses.GroupBy(e => e.Category).OrderByDescending(g => g.Sum(e => e.Amount)).Select(g => S(g.Key, M(g.Sum(e => e.Amount)))));

        return Report("expenses", Range(from, to),
            [C("Date"), C("Category"), C("Description"), C("Method"), C("Amount", true), C("Recorded by")], rows, summary);
    }

    // ------------------------------------------------------------------ 12
    private async Task<ReportDto> ProfitLossAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from, to);
        var invoices = await InvoicesCreatedAsync(fromUtc, toUtc, ct: ct);
        var payments = await PaymentsAsync(fromUtc, toUtc, ct);
        var expenses = await db.Expenses.AsNoTracking().Where(e => e.SpentAtUtc >= fromUtc && e.SpentAtUtc < toUtc).ToListAsync(ct);
        var otherIncome = await db.Incomes.AsNoTracking().Where(i => i.ReceivedAtUtc >= fromUtc && i.ReceivedAtUtc < toUtc).SumAsync(i => i.Amount, ct);

        var grossLines = invoices.Sum(i => i.Subtotal);
        var discounts = invoices.Sum(i => i.DiscountAmount);
        var netSales = invoices.Sum(i => i.NetSales);
        var vat = invoices.Sum(i => i.VatAmount);
        var totalExpenses = expenses.Sum(e => e.Amount);
        var profit = netSales + otherIncome - totalExpenses;

        var rows = new List<IReadOnlyList<string>> { R("INCOME", ""), R("  Laundry sales at list price", M(grossLines)),
            R("  Less discounts given", M(discounts)), R("  Net sales (excl. VAT)", M(netSales)), R("  Other income", M(otherIncome)), R("EXPENSES", "") };
        rows.AddRange(expenses.GroupBy(e => e.Category).OrderByDescending(g => g.Sum(e => e.Amount)).Select(g => R($"  {g.Key}", M(g.Sum(e => e.Amount)))));
        rows.Add(R("  Total expenses", M(totalExpenses)));
        rows.Add(R(profit >= 0 ? "NET PROFIT" : "NET LOSS", M(profit)));
        rows.Add(R("", ""));
        rows.Add(R("CASH POSITION", ""));
        rows.Add(R("  Payments collected", M(payments.Sum(p => p.Amount))));
        rows.Add(R("  Other income received", M(otherIncome)));
        rows.Add(R("  Less expenses paid", M(totalExpenses)));
        rows.Add(R("  Net cash", M(payments.Sum(p => p.Amount) + otherIncome - totalExpenses)));

        return Report("profit-loss", Range(from, to), [C("Line"), C("Amount", true)], rows,
            [
                S("Sales (excl. VAT)", M(netSales)),
                S("Other income", M(otherIncome)),
                S("Expenses", M(totalExpenses)),
                S(profit >= 0 ? "Net profit" : "Net loss", M(profit)),
                S("Profit margin", netSales + otherIncome == 0 ? "-" : $"{profit / (netSales + otherIncome):P1}"),
                S("VAT charged (owed to FIRS, not income)", M(vat)),
                S("Unpaid balances on these sales", M(invoices.Sum(i => i.BalanceDue)))
            ]);
    }

    // ------------------------------------------------------------------ 13
    private async Task<ReportDto> VatAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from, to);
        var invoices = await InvoicesCreatedAsync(fromUtc, toUtc, ct: ct);
        var byMonth = to.DayNumber - from.DayNumber > 62;

        var rows = invoices
            .GroupBy(i => byMonth
                ? ReportPeriod.LocalDate(i.CreatedAtUtc).ToString("yyyy-MM", Ng)
                : ReportPeriod.LocalDate(i.CreatedAtUtc).ToString("yyyy-MM-dd", Ng))
            .OrderBy(g => g.Key)
            .Select(g => R(g.Key, g.Count().ToString(Ng), M(g.Where(i => i.VatAmount > 0).Sum(i => i.NetSales)),
                M(g.Where(i => i.VatAmount == 0).Sum(i => i.NetSales)), M(g.Sum(i => i.VatAmount)), M(g.Sum(i => i.GrandTotal))))
            .ToList();

        var rates = invoices.Select(i => i.VatRatePercent).Distinct().OrderBy(r => r).Select(r => $"{r:0.##}%");
        return Report("vat", Range(from, to),
            [C(byMonth ? "Month" : "Day"), C("Invoices", true), C("Taxable sales", true), C("Zero-rated sales", true), C("VAT", true), C("Gross", true)], rows,
            [
                S("VAT charged", M(invoices.Sum(i => i.VatAmount))),
                S("Taxable sales", M(invoices.Where(i => i.VatAmount > 0).Sum(i => i.NetSales))),
                S("Sales without VAT", M(invoices.Where(i => i.VatAmount == 0).Sum(i => i.NetSales))),
                S("Rate(s) applied", string.Join(", ", rates).DefaultIfEmpty("-")),
                S("VAT on unpaid balances", M(invoices.Where(i => i.GrandTotal > 0).Sum(i => i.VatAmount * i.BalanceDue / i.GrandTotal)))
            ]);
    }

    // ------------------------------------------------------------------ 16
    private async Task<ReportDto> IncomeExpenditureAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        var (fromUtc, toUtc) = ReportPeriod.ToUtcRange(from, to);
        var payments = await PaymentsAsync(fromUtc, toUtc, ct);
        var otherIncome = await db.Incomes.AsNoTracking().Where(i => i.ReceivedAtUtc >= fromUtc && i.ReceivedAtUtc < toUtc)
            .OrderBy(i => i.ReceivedAtUtc).ToListAsync(ct);
        var expenses = await db.Expenses.AsNoTracking().Where(e => e.SpentAtUtc >= fromUtc && e.SpentAtUtc < toUtc)
            .OrderBy(e => e.SpentAtUtc).ToListAsync(ct);

        static string D(DateTimeOffset utc) => ReportPeriod.LocalDate(utc).ToString("dd/MM/yyyy", Ng);
        var rows = new List<IReadOnlyList<string>> { R("", "", "INCOME", "") };
        var sn = 1;
        var laundry = payments.Sum(p => p.Amount);
        if (laundry > 0)
            rows.Add(R((sn++).ToString(Ng), Range(from, to), $"Laundry payments received from customers ({payments.Count} payment(s), from invoices)", M(laundry)));
        foreach (var i in otherIncome)
            rows.Add(R((sn++).ToString(Ng), D(i.ReceivedAtUtc), i.Description, M(i.Amount)));
        var totalIncome = laundry + otherIncome.Sum(i => i.Amount);
        rows.Add(R("", "", "TOTAL INCOME", M(totalIncome)));
        rows.Add(R("", "", "", ""));

        rows.Add(R("", "", "EXPENDITURE", ""));
        sn = 1;
        foreach (var e in expenses)
            rows.Add(R((sn++).ToString(Ng), D(e.SpentAtUtc), e.Category == "General" ? e.Description : $"{e.Description} ({e.Category})", M(e.Amount)));
        var totalExpenditure = expenses.Sum(e => e.Amount);
        rows.Add(R("", "", "TOTAL EXPENDITURE", M(totalExpenditure)));
        rows.Add(R("", "", "", ""));

        var result = totalIncome - totalExpenditure;
        rows.Add(R("", "", result >= 0 ? "PROFIT (income more than expenditure)" : "LOSS (expenditure more than income)", M(Math.Abs(result))));

        return Report("income-expenditure", Range(from, to),
            [C("S/N"), C("Date"), C("Description"), C("Amount", true)], rows,
            [
                S("Total income", M(totalIncome)),
                S("  of which laundry payments", M(laundry)),
                S("  of which other income", M(otherIncome.Sum(i => i.Amount))),
                S("Total expenditure", M(totalExpenditure)),
                S(result >= 0 ? "PROFIT" : "LOSS", M(Math.Abs(result)))
            ]);
    }

    // ------------------------------------------------------------------ 14
    private async Task<ReportDto> SubscriptionAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var sub = await db.TenantSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == _tenantId, ct);
        var payments = await db.SubscriptionPayments.AsNoTracking().Where(p => p.TenantId == _tenantId)
            .OrderByDescending(p => p.CreatedAtUtc).ToListAsync(ct);
        var plans = await db.SubscriptionPlans.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, ct);

        var rows = payments.Select(p => R(Time(p.CreatedAtUtc), plans.GetValueOrDefault(p.SubscriptionPlanId) ?? "-", p.Provider, p.PaymentReference,
            M(p.VerifiedAmount?.Amount ?? p.ExpectedAmount.Amount), p.IsVerifiedAndPaid ? "Verified & paid" : p.FailureReason ?? "Not completed")).ToList();

        var summary = new List<ReportSummaryItem>();
        if (sub is not null)
        {
            var dto = sub.ToDto(null, now);
            summary.Add(S("Status", dto.HasActiveAccess ? "Active" : dto.Status.ToString()));
            summary.Add(S("Current period", sub.CurrentPeriodStartUtc is { } s && sub.CurrentPeriodEndUtc is { } e
                ? $"{ReportPeriod.LocalDate(s):dd/MM/yyyy} – {ReportPeriod.LocalDate(e):dd/MM/yyyy}" : "-"));
            summary.Add(S("Days remaining", dto.DaysRemaining?.ToString(Ng) ?? "-"));
        }
        summary.Add(S("Total paid to platform", M(payments.Where(p => p.IsVerifiedAndPaid).Sum(p => p.VerifiedAmount?.Amount ?? 0))));

        return Report("subscription", $"As at {ReportPeriod.LocalTime(now)}",
            [C("Date"), C("Plan"), C("Gateway"), C("Reference"), C("Amount", true), C("Result")], rows, summary);
    }

    // ------------------------------------------------------------------ 15
    public async Task<DashboardDto> DashboardAsync(Guid tenantId, CancellationToken ct)
    {
        var business = await db.Businesses.AsNoTracking().FirstAsync(b => b.Id == tenantId, ct);
        var today = ReportPeriod.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var (monthFromUtc, _) = ReportPeriod.ToUtcRange(monthStart, today);
        var (weekFromUtc, toUtc) = ReportPeriod.ToUtcRange(today.AddDays(-6), today);
        var (todayFromUtc, _) = ReportPeriod.ToUtcRange(today, today);
        var since = monthFromUtc < weekFromUtc ? monthFromUtc : weekFromUtc;

        var invoices = await InvoicesCreatedAsync(since, toUtc, ct: ct);
        var payments = await PaymentsAsync(since, toUtc, ct);
        var monthExpenses = await db.Expenses.AsNoTracking().Where(e => e.SpentAtUtc >= monthFromUtc && e.SpentAtUtc < toUtc).SumAsync(e => e.Amount, ct);

        var open = await db.Invoices.AsNoTracking()
            .Where(i => i.Status != OrderStatus.Collected && i.Status != OrderStatus.Cancelled)
            .Select(i => new { i.Status, i.BalanceDue, i.CustomerId }).ToListAsync(ct);
        var owing = await db.Invoices.AsNoTracking().Where(i => i.BalanceDue > 0 && i.Status != OrderStatus.Cancelled)
            .Select(i => new { i.BalanceDue, i.CustomerId }).ToListAsync(ct);

        var monthInvoices = invoices.Where(i => i.CreatedAtUtc >= monthFromUtc).ToList();
        var trend = Enumerable.Range(0, 7).Select(n => today.AddDays(n - 6)).Select(d => new TrendPoint(
            d.ToString("ddd dd", Ng),
            invoices.Where(i => ReportPeriod.LocalDate(i.CreatedAtUtc) == d).Sum(i => i.GrandTotal),
            payments.Where(p => ReportPeriod.LocalDate(p.PaidAtUtc) == d).Sum(p => p.Amount))).ToList();
        var top = monthInvoices.SelectMany(i => i.Lines).GroupBy(l => l.Description)
            .Select(g => new TopItem(g.Key, g.Sum(l => l.Quantity), g.Sum(l => l.LineTotal)))
            .OrderByDescending(x => x.Revenue).Take(5).ToList();

        var sub = await db.TenantSubscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        return new DashboardDto(
            business.Currency,
            invoices.Where(i => i.CreatedAtUtc >= todayFromUtc).Sum(i => i.GrandTotal),
            payments.Where(p => p.PaidAtUtc >= todayFromUtc).Sum(p => p.Amount),
            invoices.Count(i => i.CreatedAtUtc >= todayFromUtc),
            monthInvoices.Sum(i => i.GrandTotal),
            payments.Where(p => p.PaidAtUtc >= monthFromUtc).Sum(p => p.Amount),
            monthExpenses,
            monthInvoices.Sum(i => i.NetSales) - monthExpenses,
            owing.Sum(o => o.BalanceDue),
            owing.Select(o => o.CustomerId).Distinct().Count(),
            open.Count,
            open.Count(o => o.Status == OrderStatus.ReadyForCollection),
            trend,
            top,
            open.GroupBy(o => Pretty(o.Status)).ToDictionary(g => g.Key, g => g.Count()),
            sub?.ToDto(null, DateTimeOffset.UtcNow).DaysRemaining);
    }

    // ------------------------------------------------------------------ helpers
    private Task<List<Invoice>> InvoicesCreatedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, bool includeCancelled = false, CancellationToken ct = default) =>
        db.Invoices.AsNoTracking().Include(i => i.Lines)
            .Where(i => i.CreatedAtUtc >= fromUtc && i.CreatedAtUtc < toUtc && (includeCancelled || i.Status != OrderStatus.Cancelled))
            .OrderBy(i => i.CreatedAtUtc).ToListAsync(ct);

    private Task<List<InvoicePayment>> PaymentsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
        db.InvoicePayments.AsNoTracking().Where(p => p.PaidAtUtc >= fromUtc && p.PaidAtUtc < toUtc).OrderBy(p => p.PaidAtUtc).ToListAsync(ct);

    private async Task<Dictionary<Guid, (string? Number, string? Customer)>> InvoiceNumbersAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return (await db.Invoices.AsNoTracking().Where(i => list.Contains(i.Id))
                .Select(i => new { i.Id, i.InvoiceNumber, i.CustomerName }).ToListAsync(ct))
            .ToDictionary(x => x.Id, x => ((string?)x.InvoiceNumber, (string?)x.CustomerName));
    }

    private List<ReportSummaryItem> SalesSummary(List<Invoice> invoices, List<InvoicePayment> payments) =>
    [
        S("Invoices", invoices.Count.ToString(Ng)),
        S("Sales (excl. VAT, after discounts)", M(invoices.Sum(i => i.NetSales))),
        S("Discounts given", M(invoices.Sum(i => i.DiscountAmount))),
        S("VAT", M(invoices.Sum(i => i.VatAmount))),
        S("Gross sales", M(invoices.Sum(i => i.GrandTotal))),
        S("Collected in period", M(payments.Sum(p => p.Amount))),
        S("Unpaid on these invoices", M(invoices.Sum(i => i.BalanceDue)))
    ];

    private IEnumerable<ReportSummaryItem> ByMethod(IEnumerable<InvoicePayment> payments) =>
        payments.GroupBy(p => p.Method).OrderBy(g => g.Key).Select(g => S($"  {Method(g.Key)}", M(g.Sum(p => p.Amount))));

    private ReportDto Report(string key, string period, IReadOnlyList<ReportColumn> columns, List<IReadOnlyList<string>> rows, IReadOnlyList<ReportSummaryItem> summary) =>
        new(key, Catalog.First(c => c.Key == key).Title, period, _businessName, DateTimeOffset.UtcNow, columns, rows, summary);

    private string M(decimal v) => $"{_currency} {v.ToString("N2", Ng)}";
    private static string Num(decimal v) => v.ToString("0.##", Ng);
    private static string Time(DateTimeOffset utc) => ReportPeriod.LocalTime(utc);
    private static string Range(DateOnly f, DateOnly t) => f == t ? f.ToString("dd MMM yyyy", Ng) : $"{f:dd MMM yyyy} – {t:dd MMM yyyy}";
    private static ReportColumn C(string name, bool numeric = false) => new(name, numeric);
    private static ReportSummaryItem S(string label, string value) => new(label, value);
    private static IReadOnlyList<string> R(params string[] cells) => cells;

    private static string Method(PaymentMethod m) => m switch { PaymentMethod.BankTransfer => "Bank Transfer", PaymentMethod.Pos => "POS", _ => m.ToString() };

    private static string Pretty<T>(T value) where T : struct, Enum => value switch
    {
        OrderStatus.QualityCheck => "Quality Check",
        OrderStatus.ReadyForCollection => "Ready for Collection",
        PaymentStatus.PartiallyPaid => "Partially Paid",
        _ => value.ToString()
    };
}

internal static class StringExtensions
{
    public static string DefaultIfEmpty(this string value, string fallback) => string.IsNullOrEmpty(value) ? fallback : value;
}

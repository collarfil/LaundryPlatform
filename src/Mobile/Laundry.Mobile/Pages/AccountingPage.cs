using System.Globalization;
using Laundry.Mobile.Models;
using Laundry.Mobile.Pages.Admin;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>
/// Simple accounting for the business: Income and Expenditure entries (description, amount, date),
/// a date filter (today / week / month / year / from–to) and the Income &amp; Expenditure statement with profit or loss.
/// </summary>
public sealed class AccountingPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;

    private readonly Button _incomeTab;
    private readonly Button _expenseTab;
    private readonly DatePicker _from = new() { Format = "dd/MM/yyyy", TextColor = AdminUi.Navy };
    private readonly DatePicker _to = new() { Format = "dd/MM/yyyy", TextColor = AdminUi.Navy };
    private readonly Label _periodLabel = AdminUi.H2();
    private readonly Label _totalIncome = new() { FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = AdminUi.Teal };
    private readonly Label _totalExpense = new() { FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = AdminUi.Red };
    private readonly Label _result = new() { FontSize = 18, FontAttributes = FontAttributes.Bold };
    private readonly Button _addButton = AdminUi.Primary("+ Add Income");
    private readonly VerticalStackLayout _list = new() { Spacing = 8 };

    private bool _showIncome = true;
    private List<IncomeDto> _income = [];
    private List<ExpenseDto> _expenses = [];

    public AccountingPage(LaundryApiClient api, AppNavigator navigator)
    {
        _api = api;
        _navigator = navigator;
        Title = "Accounting";
        BackgroundColor = AdminUi.Page;

        _incomeTab = Tab("Income");
        _expenseTab = Tab("Expenditure");
        _incomeTab.Clicked += async (_, _) => { _showIncome = true; await LoadAsync(); };
        _expenseTab.Clicked += async (_, _) => { _showIncome = false; await LoadAsync(); };
        _addButton.Clicked += async (_, _) => await AddOrEditAsync(null, null);

        var presets = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        foreach (var name in new[] { "Today", "This Week", "This Month", "This Year" })
        {
            var b = AdminUi.Ghost(name);
            b.HeightRequest = 36;
            b.FontSize = 12;
            b.Padding = new Thickness(12, 0);
            b.Margin = new Thickness(0, 0, 6, 6);
            b.Clicked += async (_, _) => { ApplyPreset(name); await LoadAsync(); };
            presets.Add(b);
        }
        var apply = AdminUi.Secondary("Apply Dates");
        apply.Clicked += async (_, _) => await LoadAsync();
        var dates = new Grid { ColumnDefinitions = { new(), new() }, ColumnSpacing = 10 };
        dates.Add(new VerticalStackLayout { Children = { AdminUi.Small("From"), _from } }, 0);
        dates.Add(new VerticalStackLayout { Children = { AdminUi.Small("To"), _to } }, 1);

        var statement = AdminUi.Primary("Income & Expenditure Statement (PDF)");
        statement.Clicked += async (_, _) => await OpenReportAsync("income-expenditure", 16, "Income & Expenditure Statement",
            "All income and expenses with S/N, date and amount, and the profit or loss for the period.");
        var profitLoss = AdminUi.Ghost("Annual Profit & Loss (PDF)");
        profitLoss.Clicked += async (_, _) => await OpenReportAsync("profit-loss", 12, "Profit & Loss Report",
            "Sales (excl. VAT) plus other income minus expenses. Tap 'This Year' for the annual figure.");

        var tabs = new Grid { ColumnDefinitions = { new(), new() }, ColumnSpacing = 6 };
        tabs.Add(_incomeTab, 0);
        tabs.Add(_expenseTab, 1);

        var summary = new Grid { ColumnDefinitions = { new(), new(GridLength.Auto) }, RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto) }, RowSpacing = 4 };
        summary.Add(AdminUi.Body("Income entries"), 0, 0); summary.Add(_totalIncome, 1, 0);
        summary.Add(AdminUi.Body("Expenditure entries"), 0, 1); summary.Add(_totalExpense, 1, 1);
        summary.Add(AdminUi.H2("Result"), 0, 2); summary.Add(_result, 1, 2);

        var (root, body) = AdminUi.Scaffold(LoadAsync);
        body.Add(AdminUi.Card(new VerticalStackLayout { Spacing = 8, Children = { AdminUi.H2("Period"), presets, dates, apply } }));
        body.Add(AdminUi.Card(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                _periodLabel, summary,
                AdminUi.Small("Laundry payments from customers' invoices are added to income automatically in the statement. Do not enter them again here.")
            }
        }));
        body.Add(statement);
        body.Add(profitLoss);
        body.Add(tabs);
        body.Add(_addButton);
        body.Add(_list);
        Content = root;

        ApplyPreset("This Month");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private static DateTime Picked(DatePicker p) => p.Date is DateTime d ? d : DateTime.Today;
    private DateOnly From => DateOnly.FromDateTime(Picked(_from));
    private DateOnly To => DateOnly.FromDateTime(Picked(_to));

    private void ApplyPreset(string preset)
    {
        var today = DateTime.Today;
        (_from.Date, _to.Date) = preset switch
        {
            "Today" => (today, today),
            "This Week" => (today.AddDays(-(((int)today.DayOfWeek + 6) % 7)), today),
            "This Year" => (new DateTime(today.Year, 1, 1), today),
            _ => (new DateTime(today.Year, today.Month, 1), today)
        };
    }

    private async Task LoadAsync()
    {
        try
        {
            var from = From;
            var to = To < from ? from : To;
            _income = await _api.GetIncomeAsync(from, to);
            _expenses = await _api.GetExpensesAsync(from, to);

            _periodLabel.Text = from == to ? from.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)
                : $"{from:dd MMM yyyy} – {to:dd MMM yyyy}";
            var income = _income.Sum(i => i.Amount);
            var spent = _expenses.Sum(e => e.Amount);
            _totalIncome.Text = Fmt.Money(income);
            _totalExpense.Text = Fmt.Money(spent);
            _result.Text = income >= spent ? $"Profit {Fmt.Money(income - spent)}" : $"Loss {Fmt.Money(spent - income)}";
            _result.TextColor = income >= spent ? AdminUi.Teal : AdminUi.Red;

            StyleTab(_incomeTab, _showIncome);
            StyleTab(_expenseTab, !_showIncome);
            _addButton.Text = _showIncome ? "+ Add Income" : "+ Add Expense";
            RenderList();
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Accounting", ex.Message, "OK");
        }
    }

    private void RenderList()
    {
        _list.Children.Clear();
        var sn = 1;
        if (_showIncome)
        {
            if (_income.Count == 0) _list.Add(AdminUi.Small("No income entries in this period."));
            foreach (var i in _income.OrderBy(i => i.ReceivedAtUtc))
            {
                var item = i;
                _list.Add(AdminUi.Row($"{sn++}. {i.Description}", $"{Fmt.DateOnly(i.ReceivedAtUtc)} · by {i.RecordedByName}",
                    Fmt.Money(i.Amount), AdminUi.Teal, () => _ = ManageAsync(item, null)));
            }
        }
        else
        {
            if (_expenses.Count == 0) _list.Add(AdminUi.Small("No expenses in this period."));
            foreach (var e in _expenses.OrderBy(e => e.SpentAtUtc))
            {
                var item = e;
                _list.Add(AdminUi.Row($"{sn++}. {e.Description}", $"{Fmt.DateOnly(e.SpentAtUtc)} · by {e.RecordedByName}",
                    Fmt.Money(e.Amount), AdminUi.Red, () => _ = ManageAsync(null, item)));
            }
        }
    }

    private async Task ManageAsync(IncomeDto? income, ExpenseDto? expense)
    {
        var title = income?.Description ?? expense!.Description;
        var action = await DisplayActionSheetAsync(title, "Close", "Delete", "Edit");
        try
        {
            if (action == "Edit")
            {
                await AddOrEditAsync(income, expense);
                return;
            }
            if (action != "Delete" || !await DisplayAlertAsync("Delete", $"Delete '{title}'?", "Delete", "Cancel")) return;
            if (income is not null) await _api.DeleteIncomeAsync(income.Id);
            else await _api.DeleteExpenseAsync(expense!.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Accounting", ex.Message, "OK");
        }
    }

    /// <summary>Description, amount and date: the same simple form for income and expenses.</summary>
    private async Task AddOrEditAsync(IncomeDto? income, ExpenseDto? expense)
    {
        var isIncome = income is not null || (expense is null && _showIncome);
        var editing = income is not null || expense is not null;
        var when = income?.ReceivedAtUtc ?? expense?.SpentAtUtc ?? DateTimeOffset.UtcNow;
        var form = await FormPage.ShowAsync(
            (editing ? "Edit " : "Add ") + (isIncome ? "Income" : "Expense"),
            [
                new FormField("description", "Description", isIncome ? "e.g. Sold hangers" : "e.g. Diesel for generator",
                    Initial: income?.Description ?? expense?.Description),
                new FormField("amount", "Amount (₦)", "e.g. 5000", Keyboard.Numeric,
                    (income?.Amount ?? expense?.Amount)?.ToString("0.##", CultureInfo.InvariantCulture)),
                new FormField("date", "Date (dd/mm/yyyy)", Initial: when.ToOffset(TimeSpan.FromHours(1)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture))
            ], "Save");
        if (form is null) return;

        if (!decimal.TryParse(form["amount"].Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            await DisplayAlertAsync("Amount", "Enter an amount greater than zero.", "OK");
            return;
        }
        if (!DateTime.TryParseExact(form["date"], "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            await DisplayAlertAsync("Date", "Use the format dd/mm/yyyy, e.g. 30/11/2026.", "OK");
            return;
        }
        var at = new DateTimeOffset(date.Year, date.Month, date.Day, 12, 0, 0, TimeSpan.FromHours(1));

        try
        {
            if (isIncome)
            {
                var r = new UpsertIncomeRequest(at, form["description"], amount);
                if (income is null) await _api.CreateIncomeAsync(r); else await _api.UpdateIncomeAsync(income.Id, r);
            }
            else
            {
                var r = new UpsertExpenseRequest(at, expense?.Category ?? "", form["description"], amount, expense?.Method ?? "Cash");
                if (expense is null) await _api.CreateExpenseAsync(r); else await _api.UpdateExpenseAsync(expense.Id, r);
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Accounting", ex.Message, "OK");
        }
    }

    private static Task OpenReportAsync(string key, int number, string title, string description) =>
        Shell.Current.GoToAsync(nameof(ReportViewerPage),
            new Dictionary<string, object> { ["report"] = new ReportInfoDto(key, number, title, description, "Range") });

    private static Button Tab(string text) => new() { Text = text, CornerRadius = 12, HeightRequest = 44, FontAttributes = FontAttributes.Bold };

    private static void StyleTab(Button tab, bool selected)
    {
        tab.BackgroundColor = selected ? AdminUi.Navy : Colors.White;
        tab.TextColor = selected ? Colors.White : AdminUi.Navy;
        tab.BorderColor = AdminUi.Navy;
        tab.BorderWidth = 1;
    }
}

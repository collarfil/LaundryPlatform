using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

/// <summary>Business performance dashboard (report 15) plus the list of the other 14 reports.</summary>
public partial class ReportsPage : ContentPage
{
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;

    public ReportsPage(LaundryApiClient api, AppNavigator navigator)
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
            var dashboardTask = _api.GetDashboardAsync();
            var catalogTask = _api.GetReportCatalogAsync();
            var d = await dashboardTask;
            var catalog = await catalogTask;

            TodaySales.Text = Fmt.Money(d.TodaySales, d.Currency);
            TodayInvoices.Text = $"{d.TodayInvoices} invoice(s)";
            TodayCollected.Text = Fmt.Money(d.TodayCollected, d.Currency);
            MonthSales.Text = Fmt.Money(d.MonthSales, d.Currency);
            MonthCollected.Text = $"Collected {Fmt.Money(d.MonthCollected, d.Currency)}";
            MonthProfit.Text = Fmt.Money(d.MonthNetProfit, d.Currency);
            MonthProfit.TextColor = d.MonthNetProfit >= 0 ? Color.FromArgb("#18A999") : Color.FromArgb("#C0392B");
            MonthExpenses.Text = $"Expenses {Fmt.Money(d.MonthExpenses, d.Currency)}";
            Outstanding.Text = Fmt.Money(d.OutstandingTotal, d.Currency);
            Debtors.Text = $"{d.DebtorsCount} customer(s)";
            OpenOrders.Text = d.OpenOrders.ToString();
            ReadyOrders.Text = $"{d.ReadyForCollection} ready for collection";

            RenewalBanner.IsVisible = d.SubscriptionDaysRemaining is <= 30;
            RenewalBanner.Text = $"Your annual subscription ends in {d.SubscriptionDaysRemaining} day(s). Renew from More › Subscription to avoid interruption.";

            RenderTrend(d);
            BindableLayout.SetItemsSource(TopItemsList, d.TopItemsThisMonth);
            NoTopItems.IsVisible = d.TopItemsThisMonth.Count == 0;
            BindableLayout.SetItemsSource(ReportsList, catalog.Where(r => r.Key != "dashboard").ToList());
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Error", ex.Message, "OK");
        }
        finally
        {
            Refresher.IsRefreshing = false;
        }
    }

    // Simple horizontal bars: no chart library needed.
    private void RenderTrend(DashboardDto d)
    {
        TrendList.Children.Clear();
        var max = Math.Max(1m, d.Last7Days.Max(p => p.Sales));
        foreach (var p in d.Last7Days)
        {
            var row = new Grid { ColumnDefinitions = { new(new GridLength(64)), new(GridLength.Star), new(new GridLength(110)) }, ColumnSpacing = 6 };
            row.Add(new Label { Text = p.Label, FontSize = 12, TextColor = Color.FromArgb("#5C6F82"), VerticalOptions = LayoutOptions.Center });
            var track = new Grid { HeightRequest = 14 };
            track.Add(new Border { BackgroundColor = Color.FromArgb("#E4F6F4"), StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 7 } });
            var bar = new Border
            {
                BackgroundColor = Color.FromArgb("#18A999"), StrokeThickness = 0, HorizontalOptions = LayoutOptions.Start, WidthRequest = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 7 }
            };
            track.Add(bar);
            var fraction = (double)(p.Sales / max);
            track.SizeChanged += (s, _) =>
            {
                if (s is Grid g) bar.WidthRequest = fraction > 0 ? Math.Max(8, g.Width * fraction) : 0;
            };
            row.Add(track, 1);
            row.Add(new Label { Text = Fmt.Money(p.Sales, d.Currency), FontSize = 12, TextColor = Color.FromArgb("#173B57"), HorizontalTextAlignment = TextAlignment.End, VerticalOptions = LayoutOptions.Center }, 2);
            TrendList.Children.Add(row);
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();
    private async void OnExpensesClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync(nameof(AccountingPage));

    private async void OnReportTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is ReportInfoDto r)
            await Shell.Current.GoToAsync(nameof(ReportViewerPage), new Dictionary<string, object> { ["report"] = r });
    }
}

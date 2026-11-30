using System.Text;
using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

public partial class ReportViewerPage : ContentPage, IQueryAttributable
{
    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private ReportInfoDto? _info;
    private ReportDto? _report;
    private CustomerDto? _customer;
    private CancellationTokenSource? _searchCts;

    public ReportViewerPage(LaundryApiClient api, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _navigator = navigator;
        var year = DateTime.Today.Year;
        YearPicker.ItemsSource = Enumerable.Range(year - 5, 6).Reverse().Select(y => y.ToString()).ToList();
        YearPicker.SelectedIndex = 0;
        FromPicker.Date = ToPicker.Date = DateTime.Today;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("report", out var value) && value is ReportInfoDto info)
        {
            _info = info;
            ConfigureFor(info);
        }
    }

    private void ConfigureFor(ReportInfoDto info)
    {
        Title = info.Title;
        DescriptionLabel.Text = info.Description;
        PresetsPanel.IsVisible = info.Period == "Range";
        DatesPanel.IsVisible = info.Period is "Range" or "Day" or "Month";
        ToPanel.IsVisible = info.Period == "Range";
        FromCaption.Text = info.Period switch { "Day" => "Date", "Month" => "Any day in the month", _ => "From" };
        YearPicker.IsVisible = info.Period == "Year";
        CustomerPanel.IsVisible = info.Period == "Customer";
        if (info.Period == "Range") ApplyPreset("This Month");

        // Reports without parameters run immediately.
        if (info.Period == "None")
        {
            PeriodCard.IsVisible = false;
            OnRunClicked(null, EventArgs.Empty);
        }
    }

    private static DateTime PickerDate(DatePicker p) => p.Date is DateTime d ? d : DateTime.Today;

    private string BuildQuery()
    {
        var from = PickerDate(FromPicker);
        var to = PickerDate(ToPicker);
        return _info?.Period switch
        {
            "Day" or "Month" => $"from={from:yyyy-MM-dd}",
            "Year" => $"from={YearPicker.SelectedItem}-01-01",
            "Range" => $"from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}",
            "Customer" => $"customerId={_customer?.Id}",
            _ => string.Empty
        };
    }

    private void OnPresetClicked(object? sender, EventArgs e)
    {
        if (sender is Button b) ApplyPreset(b.Text);
    }

    private void ApplyPreset(string preset)
    {
        var today = DateTime.Today;
        var monthStart = new DateTime(today.Year, today.Month, 1);
        (FromPicker.Date, ToPicker.Date) = preset switch
        {
            "Today" => (today, today),
            "This Week" => (today.AddDays(-(((int)today.DayOfWeek + 6) % 7)), today),
            "Last Month" => (monthStart.AddMonths(-1), monthStart.AddDays(-1)),
            "This Year" => (new DateTime(today.Year, 1, 1), today),
            _ => (monthStart, today)
        };
    }

    private async void OnRunClicked(object? sender, EventArgs e)
    {
        if (_info is null) return;
        if (_info.Period == "Customer" && _customer is null)
        {
            await DisplayAlertAsync("Choose a customer", "Search and tap a customer first.", "OK");
            return;
        }

        Busy.IsVisible = Busy.IsRunning = true;
        RunButton.IsEnabled = false;
        try
        {
            _report = await _api.GetReportAsync(_info.Key, BuildQuery());
            Render(_report);
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex)) await DisplayAlertAsync("Report error", ex.Message, "OK");
        }
        finally
        {
            Busy.IsVisible = Busy.IsRunning = false;
            RunButton.IsEnabled = true;
        }
    }

    private void Render(ReportDto report)
    {
        ResultPanel.IsVisible = true;
        PeriodLabel.Text = report.Period;
        BindableLayout.SetItemsSource(SummaryList, report.Summary);
        RowsCaption.Text = report.Rows.Count == 0 ? "No records for this period." : $"{report.Rows.Count} row(s) — scroll sideways to see all columns.";

        TableGrid.Children.Clear();
        TableGrid.RowDefinitions.Clear();
        TableGrid.ColumnDefinitions.Clear();
        if (report.Rows.Count == 0) return;

        foreach (var c in report.Columns)
            TableGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(c.IsNumeric ? 120 : 150)));

        void AddRow(IReadOnlyList<string> cells, int rowIndex, bool header)
        {
            TableGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var bg = header ? Color.FromArgb("#173B57") : rowIndex % 2 == 0 ? Colors.White : Color.FromArgb("#F4F7FA");
            for (var i = 0; i < report.Columns.Count; i++)
            {
                var label = new Label
                {
                    Text = i < cells.Count ? cells[i] : "",
                    FontSize = 12,
                    Padding = new Thickness(6, 6),
                    BackgroundColor = bg,
                    TextColor = header ? Colors.White : Color.FromArgb("#173B57"),
                    FontAttributes = header ? FontAttributes.Bold : FontAttributes.None,
                    HorizontalTextAlignment = report.Columns[i].IsNumeric ? TextAlignment.End : TextAlignment.Start
                };
                TableGrid.Add(label, i, rowIndex);
            }
        }

        AddRow(report.Columns.Select(c => c.Name).ToList(), 0, header: true);
        for (var r = 0; r < report.Rows.Count; r++)
            AddRow(report.Rows[r], r + 1, header: false);
    }

    private async void OnSharePdfClicked(object? sender, EventArgs e)
    {
        if (_info is null) return;
        try
        {
            var bytes = await _api.DownloadReportPdfAsync(_info.Key, BuildQuery());
            var path = Path.Combine(FileSystem.CacheDirectory, $"{_info.Key}-{DateTime.Now:yyyyMMdd-HHmm}.pdf");
            await File.WriteAllBytesAsync(path, bytes);
            await Share.Default.RequestAsync(new ShareFileRequest { Title = _info.Title, File = new ShareFile(path, "application/pdf") });
        }
        catch (Exception ex) { await DisplayAlertAsync("Error", ex.Message, "OK"); }
    }

    private async void OnShareCsvClicked(object? sender, EventArgs e)
    {
        if (_report is null) return;
        static string Esc(string v) => v.Contains(',') || v.Contains('"') ? $"\"{v.Replace("\"", "\"\"")}\"" : v;

        var sb = new StringBuilder();
        sb.AppendLine(Esc($"{_report.BusinessName} - {_report.Title} - {_report.Period}"));
        sb.AppendLine(string.Join(',', _report.Columns.Select(c => Esc(c.Name))));
        foreach (var row in _report.Rows) sb.AppendLine(string.Join(',', row.Select(Esc)));
        sb.AppendLine();
        foreach (var s in _report.Summary) sb.AppendLine($"{Esc(s.Label)},{Esc(s.Value)}");

        var path = Path.Combine(FileSystem.CacheDirectory, $"{_report.Key}-{DateTime.Now:yyyyMMdd-HHmm}.csv");
        await File.WriteAllTextAsync(path, sb.ToString(), new UTF8Encoding(true));
        await Share.Default.RequestAsync(new ShareFileRequest { Title = _report.Title, File = new ShareFile(path, "text/csv") });
    }

    private async void OnCustomerSearchChanged(object? sender, TextChangedEventArgs e)
    {
        var text = e.NewTextValue?.Trim() ?? "";
        _searchCts?.Cancel();
        if (text.Length < 2) { BindableLayout.SetItemsSource(CustomerResults, null); return; }
        var cts = _searchCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(300, cts.Token);
            var results = await _api.SearchCustomersAsync(text);
            if (!cts.IsCancellationRequested) BindableLayout.SetItemsSource(CustomerResults, results.Take(8).ToList());
        }
        catch (TaskCanceledException) { }
        catch (Exception ex) { await DisplayAlertAsync("Error", ex.Message, "OK"); }
    }

    private void OnCustomerPicked(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is not CustomerDto c) return;
        _customer = c;
        SelectedCustomerLabel.Text = $"Selected: {c.FullName} ({c.PhoneNumber})";
        BindableLayout.SetItemsSource(CustomerResults, null);
        CustomerSearch.Text = string.Empty;
        OnRunClicked(null, EventArgs.Empty);
    }
}

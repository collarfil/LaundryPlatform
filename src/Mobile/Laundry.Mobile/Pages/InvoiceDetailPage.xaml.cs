using System.Globalization;
using Laundry.Mobile.Models;
using Laundry.Mobile.Services;

namespace Laundry.Mobile.Pages;

[QueryProperty(nameof(InvoiceId), "id")]
public partial class InvoiceDetailPage : ContentPage
{
    private static readonly string[] Methods = ["Cash", "BankTransfer", "Pos", "Other"];

    private readonly LaundryApiClient _api;
    private readonly AppNavigator _navigator;
    private readonly SessionService _session;
    private InvoiceDto? _invoice;

    public string? InvoiceId { get; set; }

    public InvoiceDetailPage(LaundryApiClient api, SessionService session, AppNavigator navigator)
    {
        InitializeComponent();
        _api = api;
        _navigator = navigator;
        _session = session;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Guid.TryParse(InvoiceId, out var id))
            await RunAsync(async () => Render(await _api.GetInvoiceAsync(id)));
    }

    private void Render(InvoiceDto invoice)
    {
        _invoice = invoice;
        Title = invoice.InvoiceNumber;
        InvoiceNumberLabel.Text = invoice.InvoiceNumber;
        StatusBadge.Text = Fmt.Status(invoice.Status);
        CustomerLabel.Text = $"{invoice.CustomerName} · {invoice.CustomerPhone}";
        MetaLabel.Text = $"{Fmt.Date(invoice.CreatedAtUtc)} · Cashier: {invoice.CreatedByName}";
        NotesLabel.Text = invoice.Notes ?? string.Empty;
        NotesLabel.IsVisible = !string.IsNullOrWhiteSpace(invoice.Notes);

        BindableLayout.SetItemsSource(LinesList, invoice.Lines);
        BindableLayout.SetItemsSource(PaymentsList, invoice.Payments);
        BindableLayout.SetItemsSource(HistoryList, invoice.StatusHistory.Reverse().ToList());
        NoPaymentsLabel.IsVisible = invoice.Payments.Count == 0;

        SubtotalLabel.Text = Fmt.Money(invoice.Subtotal, invoice.Currency);
        DiscountRow.IsVisible = invoice.DiscountAmount > 0;
        DiscountCaption.Text = string.IsNullOrWhiteSpace(invoice.DiscountReason) ? "Discount" : $"Discount ({invoice.DiscountReason})";
        DiscountLabel.Text = $"-{Fmt.Money(invoice.DiscountAmount, invoice.Currency)}";
        VatCaption.Text = $"VAT ({invoice.VatRatePercent:0.##}%)";
        VatLabel.Text = Fmt.Money(invoice.VatAmount, invoice.Currency);
        TotalLabel.Text = Fmt.Money(invoice.GrandTotal, invoice.Currency);
        PaidLabel.Text = Fmt.Money(invoice.AmountPaid, invoice.Currency);
        BalanceLabel.Text = Fmt.Money(invoice.BalanceDue, invoice.Currency);
        PaymentStatusLabel.Text = Fmt.Status(invoice.PaymentStatus);
        PaymentStatusLabel.TextColor = invoice.PaymentStatus switch
        {
            "Paid" => Color.FromArgb("#18A999"),
            "PartiallyPaid" => Color.FromArgb("#D99A32"),
            _ => Color.FromArgb("#C0392B")
        };

        var closed = invoice.Status is "Collected" or "Cancelled";
        PaymentButton.IsEnabled = invoice.BalanceDue > 0 && invoice.Status != "Cancelled";
        StatusButton.IsEnabled = !closed;
        CollectButton.IsVisible = !closed;
        CollectButton.Text = invoice.BalanceDue > 0
            ? $"Collect {Fmt.Money(invoice.BalanceDue)} & Release"
            : "Release to Customer (Collected)";
    }

    private async void OnRecordPaymentClicked(object? sender, EventArgs e)
    {
        if (_invoice is null) return;
        var amountText = await DisplayPromptAsync("Record payment",
            $"Balance due: {Fmt.Money(_invoice.BalanceDue)}\nAmount received:", "Next", "Cancel",
            initialValue: _invoice.BalanceDue.ToString("0.##", CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
        if (string.IsNullOrWhiteSpace(amountText)) return;
        if (!decimal.TryParse(amountText.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            await DisplayAlertAsync("Invalid amount", "Enter an amount greater than zero.", "OK");
            return;
        }

        var labels = Methods.Select(Fmt.Status).ToArray();
        var chosen = await DisplayActionSheetAsync("Payment method", "Cancel", null, labels);
        var index = Array.IndexOf(labels, chosen);
        if (index < 0) return;

        string? reference = null;
        if (Methods[index] != "Cash")
            reference = await DisplayPromptAsync("Reference (optional)", "Transfer / POS reference:", "Save", "Skip");

        var id = _invoice.Id;
        await RunAsync(async () => Render(await _api.RecordPaymentAsync(id, new RecordPaymentRequest(amount, Methods[index], reference))));
    }

    private async void OnUpdateStatusClicked(object? sender, EventArgs e)
    {
        if (_invoice is null) return;
        var current = Array.IndexOf(OrderStatuses.Pipeline, _invoice.Status);
        var options = OrderStatuses.Pipeline.Skip(current + 1).Select(Fmt.Status).ToList();
        if (_invoice.AmountPaid == 0 && _session.IsBusinessAdmin) options.Add("Cancel Order");

        var chosen = await DisplayActionSheetAsync($"Move {_invoice.InvoiceNumber} to…", "Close", null, options.ToArray());
        if (chosen is null || chosen == "Close") return;

        var next = chosen == "Cancel Order"
            ? "Cancelled"
            : OrderStatuses.Pipeline.First(s => Fmt.Status(s) == chosen);

        // Releasing clothes always goes through the collection step (balance must be paid first).
        if (next == "Collected")
        {
            OnCollectClicked(sender, e);
            return;
        }
        string? note = null;
        if (next == "Cancelled")
        {
            var form = await FormPage.ShowAsync($"Cancel {_invoice.InvoiceNumber}",
                [new FormField("reason", "Reason for cancelling (recorded in the security log)", "e.g. Customer changed mind")],
                "Cancel Order", "This cannot be undone.");
            if (form is null) return;
            note = form["reason"];
        }

        var id = _invoice.Id;
        await RunAsync(async () => Render(await _api.ChangeStatusAsync(id, new ChangeStatusRequest(next, note))));

        // Most customers want to know the moment their clothes are ready.
        if (next == "ReadyForCollection" && _invoice is { Status: "ReadyForCollection" } ready
            && await DisplayAlertAsync("Tell the customer?", $"Send {ready.CustomerName} a WhatsApp message that the order is ready?", "Send Message", "Not now"))
            await CustomerMessages.SendAsync(this, ready.CustomerPhone, CustomerMessages.Build(CustomerMessages.Ready, ready, _session));
    }

    private async void OnMessageCustomerClicked(object? sender, EventArgs e)
    {
        if (_invoice is null) return;
        var invoice = _invoice;
        var options = CustomerMessages.OptionsFor(invoice);
        if (options.Length == 0) return;
        var chosen = await DisplayActionSheetAsync($"Message {invoice.CustomerName} on WhatsApp", "Cancel", null, options);
        if (chosen is null || !options.Contains(chosen)) return;
        await CustomerMessages.SendAsync(this, invoice.CustomerPhone, CustomerMessages.Build(chosen, invoice, _session));
    }

    /// <summary>Customer collects: any outstanding balance is paid in full first, leaving 0.00.</summary>
    private async void OnCollectClicked(object? sender, EventArgs e)
    {
        if (_invoice is null) return;
        var invoice = _invoice;
        var method = "Cash";
        string? reference = null;

        if (invoice.BalanceDue > 0)
        {
            var labels = Methods.Select(Fmt.Status).ToArray();
            var chosen = await DisplayActionSheetAsync(
                $"Customer must pay {Fmt.Money(invoice.BalanceDue)} before collecting. How did they pay?", "Cancel", null, labels);
            var index = Array.IndexOf(labels, chosen);
            if (index < 0) return;
            method = Methods[index];
            if (method != "Cash")
                reference = await DisplayPromptAsync("Reference (optional)", "Transfer / POS reference:", "Save", "Skip");

            if (!await DisplayAlertAsync("Confirm collection",
                    $"Received {Fmt.Money(invoice.BalanceDue)} by {Fmt.Status(method)} and releasing {invoice.InvoiceNumber} to {invoice.CustomerName}?",
                    "Confirm", "Cancel"))
                return;
        }
        else if (!await DisplayAlertAsync("Confirm collection", $"Release {invoice.InvoiceNumber} to {invoice.CustomerName}?", "Release", "Cancel"))
        {
            return;
        }

        await RunAsync(async () => Render(await _api.CollectAsync(invoice.Id, new CollectRequest(method, reference))));
    }

    private string BusinessName => _session.Session?.Business?.Name ?? "our laundry";

    private string WhatsAppCaption(InvoiceDto i)
    {
        var firstName = i.CustomerName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? i.CustomerName;
        var balance = i.BalanceDue > 0 ? $"Balance due: {Fmt.Money(i.BalanceDue, i.Currency)}." : "Fully paid. Thank you!";
        return $"Hello {firstName}, thank you for choosing {BusinessName}.\n"
             + $"Your invoice {i.InvoiceNumber} is attached.\n"
             + $"Total: {Fmt.Money(i.GrandTotal, i.Currency)} · Paid: {Fmt.Money(i.AmountPaid, i.Currency)}. {balance}\n"
             + $"Order status: {Fmt.Status(i.Status)}.";
    }

    /// <summary>Downloads the saved invoice PDF into the app's private cache.</summary>
    private async Task<string> DownloadPdfAsync(InvoiceDto invoice)
    {
        var bytes = await _api.DownloadInvoicePdfAsync(invoice.Id);
        var path = Path.Combine(FileSystem.CacheDirectory, $"{invoice.InvoiceNumber}.pdf");
        await File.WriteAllBytesAsync(path, bytes);
        return path;
    }

    private async void OnWhatsAppClicked(object? sender, EventArgs e)
    {
        if (_invoice is null) return;
        var invoice = _invoice;
        var number = WhatsAppSender.ToWhatsAppNumber(invoice.CustomerPhone);
        if (number is null)
        {
            await DisplayAlertAsync("WhatsApp", $"{invoice.CustomerPhone} does not look like a valid phone number. Update the customer's number first.", "OK");
            return;
        }

        await RunAsync(async () =>
        {
            var path = await DownloadPdfAsync(invoice);
            var apps = WhatsAppSender.InstalledApps();
            if (apps.Count == 0)
            {
                if (await DisplayAlertAsync("WhatsApp not installed",
                        "WhatsApp is not installed on this phone. Share the invoice another way?", "Share", "Cancel"))
                    await SharePdfFileAsync(invoice, path);
                return;
            }

            var package = apps[0];
            if (apps.Count > 1)
            {
                var choice = await DisplayActionSheetAsync("Send with", "Cancel", null, "WhatsApp", "WhatsApp Business");
                if (choice is null or "Cancel") return;
                package = choice == "WhatsApp Business" ? WhatsAppSender.WhatsAppBusiness : WhatsAppSender.WhatsApp;
            }

            if (!WhatsAppSender.TrySendFile(package, number, path, "application/pdf", WhatsAppCaption(invoice)))
                await SharePdfFileAsync(invoice, path);
        });
    }

    private async void OnSharePdfClicked(object? sender, EventArgs e)
    {
        if (_invoice is null) return;
        var invoice = _invoice;
        await RunAsync(async () => await SharePdfFileAsync(invoice, await DownloadPdfAsync(invoice)));
    }

    private static Task SharePdfFileAsync(InvoiceDto invoice, string path) =>
        Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = $"Invoice {invoice.InvoiceNumber}",
            File = new ShareFile(path, "application/pdf")
        });

    private async void OnShareReceiptClicked(object? sender, EventArgs e)
    {
        if (_invoice is null) return;
        var invoice = _invoice;
        var choice = await DisplayActionSheetAsync("Receipt", "Cancel", null,
            "Send receipt text on WhatsApp", "Share / print receipt text");
        if (choice is null or "Cancel") return;

        await RunAsync(async () =>
        {
            // Plain-text receipt: fits WhatsApp messages and most Bluetooth thermal-printer apps.
            var text = await _api.GetReceiptTextAsync(invoice.Id);
            var number = WhatsAppSender.ToWhatsAppNumber(invoice.CustomerPhone);
            if (choice.StartsWith("Send") && number is not null)
                await WhatsAppSender.OpenChatWithTextAsync(number, text);
            else
                await Share.Default.RequestAsync(new ShareTextRequest { Title = $"Receipt {invoice.InvoiceNumber}", Text = text });
        });
    }

    private async Task RunAsync(Func<Task> action)
    {
        Busy.IsVisible = Busy.IsRunning = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            if (!await _navigator.HandleAccessErrorAsync(ex))
                await DisplayAlertAsync("Error", ex.Message, "OK");
        }
        finally
        {
            Busy.IsVisible = Busy.IsRunning = false;
        }
    }
}

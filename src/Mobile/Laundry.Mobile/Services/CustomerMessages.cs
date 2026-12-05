using Laundry.Mobile.Models;

namespace Laundry.Mobile.Services;

/// <summary>
/// Ready-made WhatsApp messages to customers (order received, ready for collection, payment reminders).
/// The message opens in the customer's WhatsApp chat for the cashier to review and press Send, so nothing
/// is sent without a person seeing it, and it costs nothing (no SMS gateway).
/// </summary>
public static class CustomerMessages
{
    public const string Received = "Order received";
    public const string Ready = "Ready for collection";
    public const string Reminder = "Payment reminder";
    public const string ThankYou = "Thank you (after collection)";

    public static string[] OptionsFor(InvoiceDto invoice)
    {
        var options = new List<string>();
        if (invoice.Status is not ("Collected" or "Cancelled")) options.Add(Received);
        if (invoice.Status == "ReadyForCollection") options.Add(Ready);
        if (invoice.BalanceDue > 0 && invoice.Status != "Cancelled") options.Add(Reminder);
        if (invoice.Status == "Collected") options.Add(ThankYou);
        return options.ToArray();
    }

    public static string Build(string template, InvoiceDto i, SessionService session)
    {
        var business = session.Session?.Business?.Name ?? "our laundry";
        var contact = session.Session?.Business?.PhoneNumber is { Length: > 0 } p ? $" Call us on {p} if you have any questions." : string.Empty;
        var firstName = i.CustomerName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? i.CustomerName;
        var pieces = i.Lines.Sum(l => l.Quantity);
        var money = $"Total {Fmt.Money(i.GrandTotal, i.Currency)}, paid {Fmt.Money(i.AmountPaid, i.Currency)}, balance {Fmt.Money(i.BalanceDue, i.Currency)}.";

        return template switch
        {
            Received =>
                $"Hello {firstName}, thank you for choosing {business}. We have received your {pieces:0.##} item(s) (invoice {i.InvoiceNumber}). " +
                money +
                (i.ExpectedReadyAtUtc is { } due ? $" Expected ready: {Fmt.DateOnly(due)}." : string.Empty) +
                " We will let you know when it is ready." + contact,
            Ready =>
                $"Hello {firstName}, good news! Your laundry (invoice {i.InvoiceNumber}, {pieces:0.##} item(s)) is ready for collection at {business}. " +
                (i.BalanceDue > 0
                    ? $"Please pay the balance of {Fmt.Money(i.BalanceDue, i.Currency)} when you come to collect."
                    : "It is fully paid. Just come and pick it up.") + contact,
            Reminder =>
                $"Hello {firstName}, this is a friendly reminder from {business}. Invoice {i.InvoiceNumber} has an outstanding balance of " +
                $"{Fmt.Money(i.BalanceDue, i.Currency)} (total {Fmt.Money(i.GrandTotal, i.Currency)}). " +
                "You can pay by transfer or when you collect your clothes. Thank you." + contact,
            ThankYou =>
                $"Hello {firstName}, thank you for collecting your laundry from {business} (invoice {i.InvoiceNumber}). " +
                "We hope you are happy with the service and look forward to seeing you again!" + contact,
            _ => string.Empty
        };
    }

    /// <summary>Reminder for a customer who owes on one or more invoices (from the debtors list).</summary>
    public static string DebtReminder(DebtorDto d, SessionService session)
    {
        var business = session.Session?.Business?.Name ?? "our laundry";
        var currency = session.Currency;
        var firstName = d.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? d.FullName;
        var contact = session.Session?.Business?.PhoneNumber is { Length: > 0 } p ? $" Call us on {p} if you have any questions." : string.Empty;
        return $"Hello {firstName}, this is a friendly reminder from {business}. You have an outstanding balance of " +
               $"{Fmt.Money(d.Outstanding, currency)} on {d.InvoicesOwing} invoice(s). " +
               "You can pay by transfer or at our shop. Thank you." + contact;
    }

    /// <summary>Opens the customer's WhatsApp chat with the message typed in, ready to send.</summary>
    public static async Task<bool> SendAsync(Page page, string phone, string message)
    {
        var number = WhatsAppSender.ToWhatsAppNumber(phone);
        if (number is null)
        {
            await page.DisplayAlertAsync("WhatsApp", $"{phone} does not look like a valid phone number. Update the customer's number first.", "OK");
            return false;
        }
        try
        {
            await WhatsAppSender.OpenChatWithTextAsync(number, message);
            return true;
        }
        catch (Exception)
        {
            // No WhatsApp and no browser: let them copy/share the message some other way.
            await Share.Default.RequestAsync(new ShareTextRequest { Title = "Message customer", Text = message });
            return true;
        }
    }
}

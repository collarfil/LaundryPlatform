namespace Laundry.Mobile.Services;

/// <summary>
/// Sends invoices to a customer's own WhatsApp chat.
/// - PDF: opens WhatsApp (or WhatsApp Business) directly on the customer's chat with the PDF attached and a caption.
/// - Text: opens the customer's chat with a pre-written message (wa.me link; works even without the app installed).
/// Falls back to the normal Android share sheet when WhatsApp is not installed.
/// </summary>
public static class WhatsAppSender
{
    public const string WhatsApp = "com.whatsapp";
    public const string WhatsAppBusiness = "com.whatsapp.w4b";

    /// <summary>
    /// Converts a Nigerian or international phone number to WhatsApp's format (country code, digits only).
    /// 0803 000 1122 → 2348030001122; +234 803… → 234803…; 803… (10 digits) → 234803…
    /// </summary>
    public static string? ToWhatsAppNumber(string? phone, string defaultCountryCode = "234")
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (phone.TrimStart().StartsWith("+")) return digits.Length >= 8 ? digits : null;
        if (digits.StartsWith("00")) digits = digits[2..];
        else if (digits.StartsWith(defaultCountryCode) && digits.Length > 10) { /* already international */ }
        else if (digits.StartsWith('0') && digits.Length == 11) digits = defaultCountryCode + digits[1..];
        else if (digits.Length == 10) digits = defaultCountryCode + digits;
        return digits.Length >= 10 ? digits : null;
    }

    /// <summary>Which WhatsApp apps are installed (WhatsApp, WhatsApp Business).</summary>
    public static IReadOnlyList<string> InstalledApps()
    {
        var found = new List<string>();
#if ANDROID
        var pm = Platform.AppContext.PackageManager!;
        foreach (var pkg in new[] { WhatsApp, WhatsAppBusiness })
        {
            try
            {
                if (OperatingSystem.IsAndroidVersionAtLeast(33))
                    pm.GetPackageInfo(pkg, Android.Content.PM.PackageManager.PackageInfoFlags.Of(0L));
                else
#pragma warning disable CA1422 // older Android versions only offer the int-flags overload
                    pm.GetPackageInfo(pkg, 0);
#pragma warning restore CA1422
                found.Add(pkg);
            }
            catch (Android.Content.PM.PackageManager.NameNotFoundException)
            {
            }
        }
#endif
        return found;
    }

    /// <summary>
    /// Opens the customer's WhatsApp chat with the PDF attached. Returns false if WhatsApp is not installed
    /// (the caller should then fall back to the share sheet).
    /// </summary>
    public static bool TrySendFile(string package, string whatsAppNumber, string filePath, string mimeType, string caption)
    {
#if ANDROID
        var context = Platform.CurrentActivity ?? (Android.Content.Context)Platform.AppContext;
        var file = new Java.IO.File(filePath);
        // The app's private FileProvider: WhatsApp gets temporary read access to this one file only.
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(context, $"{context.PackageName}.fileProvider", file);

        var intent = new Android.Content.Intent(Android.Content.Intent.ActionSend);
        intent.SetType(mimeType);
        intent.SetPackage(package);
        intent.PutExtra(Android.Content.Intent.ExtraStream, uri);
        intent.PutExtra(Android.Content.Intent.ExtraText, caption);
        intent.PutExtra("jid", $"{whatsAppNumber}@s.whatsapp.net"); // opens this contact's chat directly
        intent.AddFlags(Android.Content.ActivityFlags.GrantReadUriPermission);
        if (context is not Android.App.Activity)
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);

        try
        {
            context.StartActivity(intent);
            return true;
        }
        catch (Android.Content.ActivityNotFoundException)
        {
            return false;
        }
#else
        return false;
#endif
    }

    /// <summary>Opens the customer's chat with a pre-filled text message.</summary>
    public static Task OpenChatWithTextAsync(string whatsAppNumber, string text) =>
        Launcher.Default.OpenAsync(new Uri($"https://wa.me/{whatsAppNumber}?text={Uri.EscapeDataString(text)}"));
}

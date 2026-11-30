using Laundry.Mobile.Models;

namespace Laundry.Mobile.Services;

/// <summary>Change-password flow shared by every role (super admin, business admin, attendant).</summary>
public static class PasswordPrompt
{
    public static async Task ChangeAsync(Page page, LaundryApiClient api, SessionService session)
    {
        var form = await Pages.FormPage.ShowAsync("Change Password",
        [
            new Pages.FormField("current", "Current password", IsPassword: true),
            new Pages.FormField("next", "New password (8+ characters, letters and numbers)", IsPassword: true),
            new Pages.FormField("confirm", "Type the new password again", IsPassword: true)
        ], "Change Password");
        if (form is null) return;
        var current = form["current"];
        var next = form["next"];
        if (form["confirm"] != next)
        {
            await page.DisplayAlertAsync("Change password", "The new passwords do not match.", "OK");
            return;
        }

        try
        {
            // The server signs out every other phone; this phone receives a fresh session.
            await session.SaveAsync(await api.ChangePasswordAsync(new ChangePasswordRequest(current, next)));
            await page.DisplayAlertAsync("Change password", "Password changed. Any other phone signed in with your account has been signed out.", "OK");
        }
        catch (Exception ex)
        {
            await page.DisplayAlertAsync("Change password", ex.Message, "OK");
        }
    }
}

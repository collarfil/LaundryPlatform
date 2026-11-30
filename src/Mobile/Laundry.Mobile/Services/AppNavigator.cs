namespace Laundry.Mobile.Services;

/// <summary>Sends each user to the right area for their role and subscription state.</summary>
public sealed class AppNavigator(SessionService session)
{
    public const string Onboarding = "//Onboarding";
    public const string Login = "//Login";
    public const string Subscription = "//Subscription";
    public const string Admin = "//Admin";
    public const string Main = "//Main";

    public Task GoHomeAsync()
    {
        if (!session.IsSignedIn) return GoAsync(Login);
        if (session.IsSuperAdmin) return GoAsync(Admin);
        if (!session.HasActiveBusinessAccess) return GoAsync(Subscription);
        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
            (Shell.Current as AppShell)?.ApplyRole(session.IsBusinessAdmin);
            await Shell.Current.GoToAsync(Main);
        });
    }

    public Task SignOutAsync()
    {
        session.Clear();
        return GoAsync(Login);
    }

    /// <summary>Call from any page when an API error says the subscription lapsed or the business was suspended.</summary>
    public async Task<bool> HandleAccessErrorAsync(Exception ex)
    {
        if (ex is not ApiException api) return false;
        if (api.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            await SignOutAsync();
            return true;
        }
        if (api.IsSubscriptionProblem)
        {
            await GoAsync(Subscription);
            return true;
        }
        return false;
    }

    private static Task GoAsync(string route) =>
        MainThread.InvokeOnMainThreadAsync(() => Shell.Current.GoToAsync(route));
}

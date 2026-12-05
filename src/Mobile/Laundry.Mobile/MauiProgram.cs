using Laundry.Mobile.Pages;
using Laundry.Mobile.Pages.Admin;
using Laundry.Mobile.Services;
using Microsoft.Extensions.Logging;

namespace Laundry.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        builder.Services.AddSingleton<ApiConfig>();
        builder.Services.AddSingleton<SessionService>();
        builder.Services.AddSingleton<AppNavigator>();
        builder.Services.AddTransient<AuthHeaderHandler>();
        builder.Services.AddHttpClient<LaundryApiClient>(client => client.Timeout = TimeSpan.FromSeconds(90)) // free cloud servers can take ~1 minute to wake up
            .AddHttpMessageHandler<AuthHeaderHandler>();

        builder.Services.AddTransient<StartupPage>();
        builder.Services.AddTransient<OnboardingPage>();
        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<RegisterBusinessPage>();
        builder.Services.AddTransient<SubscriptionPaymentPage>();
        builder.Services.AddTransient<AdminDashboardPage>();
        builder.Services.AddTransient<AdminBusinessesPage>();
        builder.Services.AddTransient<AdminPricingPage>();
        builder.Services.AddTransient<AdminSettingsPage>();
        builder.Services.AddTransient<NewInvoicePage>();
        builder.Services.AddTransient<OrdersPage>();
        builder.Services.AddTransient<InvoiceDetailPage>();
        builder.Services.AddTransient<MorePage>();
        builder.Services.AddTransient<BusinessSettingsPage>();
        builder.Services.AddTransient<StaffPage>();
        builder.Services.AddTransient<PriceListPage>();
        builder.Services.AddTransient<AccountingPage>();
        builder.Services.AddTransient<ReportsPage>();
        builder.Services.AddTransient<ReportViewerPage>();
        builder.Services.AddTransient<AuditLogPage>();
        builder.Services.AddTransient<CustomersPage>();
        builder.Services.AddTransient<CustomerDetailPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}

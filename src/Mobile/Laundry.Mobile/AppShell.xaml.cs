using Laundry.Mobile.Pages;

namespace Laundry.Mobile;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Pages pushed on top of the current area.
        Routing.RegisterRoute(nameof(RegisterBusinessPage), typeof(RegisterBusinessPage));
        Routing.RegisterRoute(nameof(InvoiceDetailPage), typeof(InvoiceDetailPage));
        Routing.RegisterRoute(nameof(BusinessSettingsPage), typeof(BusinessSettingsPage));
        Routing.RegisterRoute(nameof(StaffPage), typeof(StaffPage));
        Routing.RegisterRoute(nameof(PriceListPage), typeof(PriceListPage));
        Routing.RegisterRoute(nameof(AccountingPage), typeof(AccountingPage));
        Routing.RegisterRoute(nameof(ReportViewerPage), typeof(ReportViewerPage));
        Routing.RegisterRoute(nameof(AuditLogPage), typeof(AuditLogPage));
        Routing.RegisterRoute(nameof(CustomerDetailPage), typeof(CustomerDetailPage));
    }

    /// <summary>Reports and expenses are for the business admin only (the server enforces this too).</summary>
    public void ApplyRole(bool isBusinessAdmin) => ReportsTab.IsVisible = isBusinessAdmin;
}

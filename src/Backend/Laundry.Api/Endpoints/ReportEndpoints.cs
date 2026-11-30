using Laundry.Api.Contracts;
using Laundry.Api.Reports;
using Laundry.Api.Security;

namespace Laundry.Api.Endpoints;

/// <summary>The 15 business reports (business admin only).</summary>
public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/reports").WithTags("Reports").RequireActiveBusiness(Policies.BusinessAdmin);

        group.MapGet("/", () => Results.Ok(ReportService.Catalog));

        group.MapGet("/dashboard", async (ReportService reports, CurrentUser currentUser, CancellationToken ct) =>
            Results.Ok(await reports.DashboardAsync(currentUser.RequireTenantId(), ct)));

        // from/to are local dates (yyyy-MM-dd). Day reports use 'from'; month reports use the month of 'from'; year reports its year.
        group.MapGet("/{key}", async (string key, DateOnly? from, DateOnly? to, Guid? customerId,
            ReportService reports, CurrentUser currentUser, CancellationToken ct) =>
        {
            var report = await reports.BuildAsync(key, currentUser.RequireTenantId(), from, to, customerId, ct);
            return report is null ? Results.NotFound(new { message = "Unknown report, or the customer was not found." }) : Results.Ok(report);
        });

        group.MapGet("/{key}/pdf", async (string key, DateOnly? from, DateOnly? to, Guid? customerId,
            ReportService reports, CurrentUser currentUser, CancellationToken ct) =>
        {
            var report = await reports.BuildAsync(key, currentUser.RequireTenantId(), from, to, customerId, ct);
            return report is null
                ? Results.NotFound(new { message = "Unknown report." })
                : Results.File(ReportPdf.Render(report), "application/pdf", $"{key}-{DateTime.UtcNow:yyyyMMdd}.pdf");
        });

        return app;
    }
}

using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Api.Services;

namespace StoreManager.Api.Features;

public static class ReportEndpoints
{
    public static void MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/reports").WithTags("Relatórios").RequireAuthorization(Policies.Management);

        app.MapGet("/api/reports/dashboard", (ReportService reports, CancellationToken ct) => reports.DashboardAsync(ct))
            .WithTags("Relatórios").RequireAuthorization(Policies.Cashier);

        g.MapGet("/summary", (DateOnly? from, DateOnly? to, ReportService reports, StoreClock clock, CancellationToken ct) =>
            reports.SummaryAsync(from ?? clock.Today, to ?? from ?? clock.Today, ct));

        g.MapGet("/compare", (DateOnly from, DateOnly to, DateOnly? compareFrom, DateOnly? compareTo, ReportService reports, CancellationToken ct) =>
            reports.CompareAsync(from, to, compareFrom, compareTo, ct));
    }
}

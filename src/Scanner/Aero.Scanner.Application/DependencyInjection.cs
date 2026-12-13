using Aero.Scanner.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Scanner.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddScannerApplication(this IServiceCollection services)
    {
        services.AddScoped<HandlingAssignmentService>();
        services.AddScoped<Tracking.TrackingRecorder>();
        services.AddScoped<Scans.ScanReceipts>();
        services.AddScoped<Inbox.InboxOperations>();
        services.AddScoped<TextMessages.IParsedMessageApplier, TextMessages.ParsedMessageApplier>();
        services.AddScoped<Flights.ITenantTimeZone, Flights.TenantTimeZone>();
        services.AddScoped<Flights.IFlightSyncService, Flights.FlightSyncService>();
        services.AddScoped<Dashboard.IDashboardRefreshService, Dashboard.DashboardRefreshService>();
        return services;
    }
}

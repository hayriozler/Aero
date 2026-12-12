using Aero.Scanner.Application.Interfaces;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Diagnostics;
using Aero.Shared.Infrastructure.Interceptors;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Messaging.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aero.Scanner.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Scanner DbContext. The connection comes from the tenant resolved for the current scope
    /// (<see cref="ITenantContext"/>), so the host must register the tenant services and resolve the tenant first.
    /// </summary>
    public static IServiceCollection AddScannerInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<QueryCollectorInterceptor>();

        services.AddDbContext<AeroScanDataContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<ITenantContext>()
                .GetRequiredSettingValue(TenantInterfaceSettingConst.ScannerConnectionStringKey);
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("MigrationHistory", "references");
                npgsql.ExecutionStrategy(dependencies => new PostgresRetryStrategy(
                    dependencies,
                    sp.GetRequiredService<ILogger<PostgresRetryStrategy>>(),
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10)));
            });
            options.AddInterceptors(
                sp.GetRequiredService<AuditInterceptor>(),
                sp.GetRequiredService<QueryCollectorInterceptor>());
#if DEBUG
            options.EnableDetailedErrors();
            options.EnableSensitiveDataLogging();
#endif
        });

        // The inbox of the same tenant database; a host that processes it adds its handlers.
        services.AddInbox<AeroScanDataContext>();

        services.AddScoped<IScannerDbContext>(sp => sp.GetRequiredService<AeroScanDataContext>());
        services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroScanDataContext>());
        services.AddScoped<DataStoreContext>(sp => sp.GetRequiredService<AeroScanDataContext>());

        return services;
    }
}

using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.Messaging;
using Aero.Flight.Infrastructure.Messaging;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Flight.Infrastructure.Persistence.Interceptors;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Infrastructure.Interceptors;
using Aero.Shared.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Aero.Shared.Contracts.Tenancy;

namespace Aero.Flight.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFlightInfrastructure(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddMemoryCache();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuditInterceptor>();
        services.AddScoped<MetadataOutboxInterceptor>();
        services.AddSingleton<ISequenceKeyAllocator, SequenceKeyAllocator>();
        services.AddScoped<FlightOutboxInterceptor>();

        // Connection comes from the tenant resolved for the current scope (middleware or background loop).
        services.AddScoped<ITenantContext, TenantContext>();

        services.AddDbContext<AeroFlightDbContext>((sp, options) =>
        {
            var audit = sp.GetRequiredService<AuditInterceptor>();
            var outbox = sp.GetRequiredService<MetadataOutboxInterceptor>();
            var flightOutbox = sp.GetRequiredService<FlightOutboxInterceptor>();
            var tenant = sp.GetRequiredService<ITenantContext>();

            options.UseNpgsql(tenant.GetSetting(TenantInterfaceSettingConst.FlightConnectionStringKey),
                npgsql => npgsql.MigrationsAssembly("Aero.Flight.Migrations")
                    .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .AddInterceptors(audit, outbox, flightOutbox);

#if DEBUG
            options.EnableDetailedErrors();
            options.EnableSensitiveDataLogging();
#endif
        });

        services.AddScoped<IFlightDbContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());
        services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroFlightDbContext>());

        services.AddScoped<IPasswordHasherService, PasswordHasherService>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IUserPermissionService, UserPermissionService>();

        services.AddSingleton<IMessageBus, RabbitMqMessageBus>();
        services.AddHostedService<InboxConsumerService>();
#if DEBUG
        services.AddHostedService<DebugMessageSinkService>();
#endif
        return services;
    }
}

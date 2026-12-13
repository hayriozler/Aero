using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Diagnostics;
using Aero.Shared.Infrastructure.Persistence;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Application.Publishing;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Aero.TextMessageParser.Infrastructure.Publishing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aero.TextMessageParser.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Publishes the parsed events to RabbitMQ, when the host has registered a connection (<c>IConnection</c>). Without one
    /// the events stay in the database.
    /// </summary>
    public static IServiceCollection AddTextMessageParserPublishing(this IServiceCollection services)
    {
        services.AddSingleton<IParsedEventPublisher, RabbitMqParsedEventPublisher>();
        services.AddHostedService<ParsedEventDispatcher>();
        return services;
    }

    public static IServiceCollection AddTextMessageParserInfrastructure(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<QueryCollector>();
        services.AddScoped<QueryCollectorInterceptor>();
        // The connection comes from the tenant set on the scope: by the request middleware or the processing loop.
        services.AddDbContext<TextMessageParserDbContext>((sp, opt) =>
        {
            var connectionString = sp.GetRequiredService<ITenantContext>()
                .GetRequiredSettingValue(TenantInterfaceSettingConst.TextParserConnectionStringKey);
            opt.UseNpgsql(connectionString, npgsql =>
                npgsql.ExecutionStrategy(dependencies => new PostgresRetryStrategy(
                    dependencies,
                    sp.GetRequiredService<ILogger<PostgresRetryStrategy>>(),
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10))));
            opt.AddInterceptors(sp.GetRequiredService<QueryCollectorInterceptor>());
#if DEBUG
            opt.EnableDetailedErrors(true);
            opt.EnableSensitiveDataLogging(true);
#endif
        });
        services.AddScoped<ITextMessageParserDbContext>(sp => sp.GetRequiredService<TextMessageParserDbContext>());
        return services;
    }
}

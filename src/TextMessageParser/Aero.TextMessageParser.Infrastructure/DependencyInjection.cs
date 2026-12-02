using Aero.Shared.Infrastructure.Diagnostics;
using Aero.Shared.Infrastructure.Persistence;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aero.TextMessageParser.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTextMessageParserInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<QueryCollector>();
        services.AddScoped<QueryCollectorInterceptor>();
        services.AddDbContext<TextMessageParserDbContext>((sp, opt) =>
        {
            opt.UseNpgsql(configuration.GetConnectionString("textmessageparser"), npgsql =>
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

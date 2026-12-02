using Aero.Fids.Application.Persistence;
using Aero.Fids.Infrastructure.Persistence;
using Aero.Shared.Application.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Fids.Infrastructure;

public static class DependencyInjection
{
    // fidsConnectionString returns the current tenant's FIDS connection string (null when not resolved in this scope).
    public static IServiceCollection AddFidsInfrastructure(this IServiceCollection services, Func<IServiceProvider, string?> fidsConnectionString)
    {
        services.AddSingleton<FidsDbContextFactory>();
        services.AddSingleton<IFidsDbContextFactory>(sp => sp.GetRequiredService<FidsDbContextFactory>());
        services.AddScoped(sp =>
        {
            var connectionString = fidsConnectionString(sp)
                ?? throw new InvalidOperationException(
                    "No FIDS connection string is set for the current tenant, or the tenant was not resolved in this scope.");
            return sp.GetRequiredService<FidsDbContextFactory>().Create(connectionString);
        });
        services.AddScoped<IFidsDbContext>(sp => sp.GetRequiredService<FidsDbContext>());
        services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<FidsDbContext>());
        return services;
    }
}

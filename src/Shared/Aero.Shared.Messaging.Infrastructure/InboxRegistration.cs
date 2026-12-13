using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Aero.Shared.Messaging.Infrastructure;

public static class InboxRegistration
{
    /// <summary>
    /// Adds the table <c>messaging.InboxMessages</c> to a model. A context has to ask for it: <c>DataStoreContext</c> only
    /// applies the configurations of its own assembly.
    /// </summary>
    public static ModelBuilder AddInbox(this ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());

    /// <summary>
    /// Registers the inbox of <typeparamref name="TContext"/> (whose model has <see cref="AddInbox(ModelBuilder)"/>) and the
    /// processor. The host registers its <see cref="IInboxHandler"/>s and calls the processor.
    /// </summary>
    public static IServiceCollection AddInbox<TContext>(this IServiceCollection services, Action<InboxOptions>? configure = null)
        where TContext : DbContext
    {
        var options = services.AddOptions<InboxOptions>();
        if (configure is not null)
            options.Configure(configure);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<InboxProcessor>();
        services.TryAddScoped<IInboxStore>(sp => new PostgresInboxStore(
            sp.GetRequiredService<TContext>(),
            sp.GetRequiredService<IOptions<InboxOptions>>(),
            sp.GetRequiredService<TimeProvider>()));
        return services;
    }
}

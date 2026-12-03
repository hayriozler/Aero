using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Api.Persistence;
using Aero.Scanner.Api.Services;
using Aero.Scanner.Api.Tenancy;
using Aero.Scanner.Api.Validators;
using Aero.ServiceDefaults;
using Aero.Shared.Application.Persistence;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Diagnostics;
using Aero.Shared.Infrastructure.Interceptors;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.Shared.WebUtilities.EndPoints;
using Aero.Shared.WebUtilities.Middlewares;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AuditInterceptor>();
builder.Services.AddScoped<QueryCollector>();
builder.Services.AddScoped<QueryCollectorInterceptor>();

builder.Services.Configure<SlowRequestOptions>(
    builder.Configuration.GetSection(SlowRequestOptions.Section));

builder.Services.AddDbContext<AeroScanDataContext>((sp, opt) =>
{
    // The tenant's Scanner database, resolved from the tenant catalog for the current scope.
    var connectionStr = sp.GetRequiredService<ScannerTenantResolver>().ScannerConnectionString
        ?? throw new InvalidOperationException("No tenant has been resolved for the current scope.");
    opt.UseNpgsql(connectionStr, npgsqlOptions =>
    {
        npgsqlOptions.MigrationsHistoryTable("MigrationHistory", "references");
        npgsqlOptions.ExecutionStrategy(dependencies => new PostgresRetryStrategy(
            dependencies,
            sp.GetRequiredService<ILogger<PostgresRetryStrategy>>(),
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10)));
    });
    opt.AddInterceptors(
        sp.GetRequiredService<AuditInterceptor>(),
        sp.GetRequiredService<QueryCollectorInterceptor>());
#if DEBUG
    opt.EnableDetailedErrors(true);
    opt.EnableSensitiveDataLogging(true);
#endif
});

builder.Services.AddScoped<IDataStoreContext>(sp => sp.GetRequiredService<AeroScanDataContext>());
builder.Services.AddScoped<DataStoreContext>(sp => sp.GetRequiredService<AeroScanDataContext>());

// Scanner is multi tenant: every tenant has its own Scanner database, found through the tenant catalog.
builder.Services.AddTenant(
    builder.Configuration.GetConnectionString("tenant")
        ?? throw new InvalidOperationException("Connection string 'tenant' is not configured."),
    builder.Configuration["Tenancy:EncryptionKey"]
        ?? throw new InvalidOperationException("Tenancy:EncryptionKey is not configured."));
builder.Services.AddScoped<ITenantContext, TenantContext>();
builder.Services.AddScoped<ScannerTenantResolver>();

// Shared identity: login, refresh, handlers, password hashing, permission policies.
builder.Services.AddSharedAuth(builder.Configuration);
builder.Services.AddUserManagement();
builder.Services.AddScannerIdentity();

builder.Services.AddScoped<HandlingAssignmentService>();

builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

builder.Services.AddAeroScanJwtAuth(builder.Configuration);

builder.Services.AddOpenApi();

builder.Services.AddScoped<DataSeedService>();
builder.Services.AddScoped<DataSeedFakerService>();

builder.Services.InstallMessageHandlers();

var app = builder.Build();

foreach (var tenant in await app.Services.GetRequiredService<ITenantStore>().GetActiveTenantsAsync())
{
    using var tenantScope = app.Logger.BeginTenantScope(tenant.Id);
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ScannerTenantResolver>().ResolveAsync(tenant);

    // Reference data and roles are seeded on every start. Initial users need Seed:InitialPassword.
    var seeder = scope.ServiceProvider.GetRequiredService<DataSeedService>();
    await seeder.SeedAsync();

    // Dummy flights are for local development only.
    if (app.Environment.IsDevelopment())
    {
        var faker = scope.ServiceProvider.GetRequiredService<DataSeedFakerService>();
        await faker.FeedDummyDataAsync(25);
    }
}
app.UseMiddleware<RequestTimingMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SlowRequestMiddleware>();
app.UseAuthentication();
app.UseMiddleware<ScannerTenantMiddleware>();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapDefaultEndpoints();
app.MapAuthEndpoints();
app.MapAuditEndpoints();
app.MapDepartureBagEndpoints();
app.MapArrivalFlightEndpoints();
app.MapDepartureFlightEndpoints();
app.MapDashboardEndpoints();
app.MapCompanyEndpoints();
app.MapHandlingContractEndpoints();
app.MapRoleEndpoints();
app.MapUserEndpoints();
app.MapHandheldTerminalEndpoints();
app.MapContainerEndpoints();
app.MapContainerTypeEndpoints();
app.MapContainerClassEndpoints();
app.MapAirlineClassMapEndpoints();
app.MapResourceStatusMapEndpoints();
app.MapSystemConfigurationEndpoints();

await app.RunAsync();

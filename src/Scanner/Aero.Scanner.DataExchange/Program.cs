using Aero.Scanner.Application;
using Aero.Scanner.DataExchange.AeroFlightSource;
using Aero.Scanner.DataExchange.Monitoring;
using Aero.Scanner.DataExchange.TextMessageParserSource;
using Aero.Scanner.Infrastructure;
using Aero.ServiceDefaults;
using Aero.Shared.Infrastructure.Diagnostics;
using Aero.Shared.WebUtilities.DependencyInjections;

// The Scanner (BRS) data exchange: how flights and baggage messages reach the BRS database from outside. It has no database of
// its own: it writes to the BRS database of each tenant, resolved from the tenant catalog, like the Scanner API does.
var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<QueryCollector>();
// The audit interceptor of the BRS database reads the user from the HTTP context; a worker has none, so the rows it writes
// are audited as "system".
builder.Services.AddHttpContextAccessor();
builder.Services.AddTenant(
    builder.Configuration.GetConnectionString("tenant")
        ?? throw new InvalidOperationException("Connection string 'tenant' is not configured."),
    builder.Configuration["Tenancy:EncryptionKey"]
        ?? throw new InvalidOperationException("Tenancy:EncryptionKey is not configured."));

builder.Services.AddScannerInfrastructure();
builder.Services.AddScannerApplication();

// The broker connection, only where it is configured: the Scanner runs without one for other AODBs and without a parser.
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("rabbitmq")))
    builder.AddRabbitMQClient("rabbitmq");

// Flights from Aero Flight, for the tenants that use it.
builder.AddAeroFlightSource();

// Baggage and flight events from the Text Message Parser over RabbitMQ, for the tenants that have the text parser interface.
builder.AddTextMessageParserSource();

// Metrics and the health check of the inbox of every Scanner tenant.
builder.Services.AddInboxMonitoring(builder.Configuration);

await builder.Build().RunAsync();

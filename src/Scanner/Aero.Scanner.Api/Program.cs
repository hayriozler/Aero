using Aero.Scanner.Api.Endpoints;
using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Api.Tenancy;
using Aero.Scanner.Application;
using Aero.Scanner.Application.Validators;
using Aero.Scanner.Infrastructure;
using Aero.Scanner.Infrastructure.TextMessageParser;
using Aero.ServiceDefaults;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Diagnostics;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.Shared.WebUtilities.EndPoints;
using Aero.Shared.WebUtilities.Middlewares;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<QueryCollector>();

builder.Services.Configure<SlowRequestOptions>(
    builder.Configuration.GetSection(SlowRequestOptions.Section));

builder.Services.AddScannerInfrastructure();
// Typed client for the Text Message Parser API (address and client app from the TextMessageParser section).
builder.Services.AddTextMessageParserClient(builder.Configuration);

builder.Services.AddTenant(
    builder.Configuration.GetConnectionString("tenant")
        ?? throw new InvalidOperationException("Connection string 'tenant' is not configured."),
    builder.Configuration["Tenancy:EncryptionKey"]
        ?? throw new InvalidOperationException("Tenancy:EncryptionKey is not configured."));
builder.Services.AddScoped<ScannerTenantResolver>();

// Shared identity: login, refresh, handlers, password hashing, permission policies.
builder.Services.AddSharedAuth(builder.Configuration);
builder.Services.AddUserManagement();
builder.Services.AddScannerIdentity();


builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

builder.Services.AddAeroScanJwtAuth(builder.Configuration);

builder.Services.AddOpenApi();

builder.Services.AddScannerApplication();
builder.Services.AddHostedService<Aero.Scanner.Api.Workers.DashboardRefreshWorker>();


var app = builder.Build();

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
app.MapDeviceTokenEndpoints();
app.MapScannerAuditEndpoints();
app.MapDepartureBagEndpoints();
app.MapArrivalBagEndpoints();
app.MapDeparturePassengerEndpoints();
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
app.MapFlightStatusMapEndpoints();
app.MapArrivalDayOffsetEndpoints();
app.MapFlightInterfaceEndpoints();
app.MapSystemConfigurationEndpoints();
app.MapTrackingPointEndpoints();
app.MapInboxEndpoints();

await app.RunAsync();

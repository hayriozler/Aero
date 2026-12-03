using Aero.ServiceDefaults;
using Aero.Shared.Domain;
using Aero.Shared.WebUtilities.Middlewares;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.TextMessageParser.Api.Endpoints;
using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Application;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services
    .AddTextMessageParserApplication()
    .AddTextMessageParserInfrastructure()
    .AddTenant(
        builder.Configuration.GetConnectionString("tenant")
            ?? throw new InvalidOperationException("Connection string 'tenant' is not configured."),
        builder.Configuration["Tenancy:EncryptionKey"]
            ?? throw new InvalidOperationException("Tenancy:EncryptionKey is not configured."));

builder.Services.Configure<SlowRequestOptions>(builder.Configuration.GetSection(SlowRequestOptions.Section));
builder.Services.Configure<MessageProcessingOptions>(builder.Configuration.GetSection(MessageProcessingOptions.Section));
builder.Services.AddOpenApi();
builder.Services.AddHostedService<MessageProcessingService>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SlowRequestMiddleware>();
app.UseMiddleware<TenantHeaderMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapTenantEndpoints();

await app.RunAsync();

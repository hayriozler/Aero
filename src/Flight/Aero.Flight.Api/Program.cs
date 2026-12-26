using Aero.Flight.Api.Endpoints.Flights;
using Aero.Flight.Api.Endpoints.Identities;
using Aero.Flight.Api.Endpoints.Metadatas;
using Aero.Flight.Api.Endpoints.Resources;
using Aero.Flight.Api.Endpoints.Rules;
using Aero.Flight.Api.Endpoints.Settings;
using Aero.Flight.Api.Endpoints.SeasonalFlightSchedules;
using Aero.Flight.Api.Infrastructure;
using Aero.Flight.Api.Infrastructure.Middleware;
using Aero.Flight.Application;
using Aero.Flight.Application.Scheduling;
using Aero.Flight.Infrastructure;
using Aero.ServiceDefaults;
using Aero.Shared.Application.Validators.Logins;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Authorization;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.Shared.WebUtilities.EndPoints;
using Aero.Shared.WebUtilities.Middlewares;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddAeroFileLogging("flight-api");
builder.AddGatewayTrust();

// Infrastructure (DB, handlers, etc.) — the AeroFlightDbContext connection is resolved per tenant.
builder.Services.Configure<Aero.Flight.Application.Datasets.DatasetOptions>(builder.Configuration.GetSection("Dataset"));
builder.Services.AddFlightInfrastructure();
builder.Services.AddFlightApplication();
builder.Services.AddSharedAuth(builder.Configuration);

// Quartz-scheduled jobs (in-memory job store, single shared scheduler; each job loops all tenants)
builder.Services.AddScheduledJobs();

// Tenant catalog (registry of tenant → encrypted connection string).
builder.Services.AddTenant(
    builder.Configuration.GetConnectionString("tenant")
        ?? throw new InvalidOperationException("Connection string 'tenant' is not configured."),
    builder.Configuration["Tenancy:EncryptionKey"]
        ?? throw new InvalidOperationException("Tenancy:EncryptionKey is not configured."));

// RabbitMQ (async consumers needed for the inbox consumer)
builder.AddRabbitMQClient("rabbitmq");

// JWT
var jwtSection = builder.Configuration.GetSection("Jwt");
builder.Services.Configure<JwtOptions>(jwtSection);
var jwtKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

// FluentValidation
builder.Services.AddValidatorsFromAssemblyContaining<LoginCommandValidator>();
builder.Services.AddValidatorsFromAssembly(typeof(DependencyInjectionService).Assembly, includeInternalTypes: true);

// OpenAPI
builder.Services.AddOpenApi();

var app = builder.Build();

app.LogAeroLifetime();
app.UseAeroRequestLogging();
app.UseGatewayTrust();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.UseMiddleware<RequestTimingMiddleware>();
app.UseMiddleware<RuleValidationExceptionMiddleware>();
app.UseHttpsRedirection();
app.UseRouting();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.MapLoginTenantEndpoint();
var tenant = app.MapGroup("/{tenantId}");
tenant.RequireTenantAccessFilter();
tenant.MapAuthEndpoints();
tenant.MapClientTokenEndpoint();
tenant.MapIdentityUserEndpoints();
tenant.MapRoleEndpoints();
tenant.MapMyPermissionEndpoints();
tenant.MapMetadataEndpoints();
tenant.MapAirlineContactEndpoints();
tenant.MapAirlineLogoEndpoints();
tenant.MapAirportImageEndpoints();
tenant.MapCompanyContactEndpoints();
tenant.MapRuleEndpoints();
tenant.MapSettingEndpoints();
tenant.MapFlightEndpoints();
tenant.MapFlightResourceEndpoints();
tenant.MapFlightParkPositionEndpoints();
tenant.MapFlightCodeShareEndpoints();
tenant.MapFlightDelayEndpoints();
tenant.MapFlightMovementMessageEndpoints();
tenant.MapSeasonalFlightScheduleEndpoints();
tenant.MapFlightServiceEndpoints();
tenant.MapFlightFieldEndpoints();
tenant.MapResourceEndpoints();

app.MapDefaultEndpoints();

await app.RunAsync();

using System.Text;
using Aero.ServiceDefaults;
using Aero.Shared.Application;
using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Validators.Logins;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Services;
using Aero.Shared.WebUtilities.DependencyInjections;
using Aero.Shared.WebUtilities.EndPoints;
using Aero.Shared.WebUtilities.Middlewares;
using Aero.TextMessageParser.Api.Auth;
using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Application;
using Aero.TextMessageParser.Application.Publishing;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Infrastructure;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddGatewayTrust();

builder.Services
    .AddTextMessageParserApplication()
    .AddTextMessageParserInfrastructure()
    .AddTenant(
        builder.Configuration.GetConnectionString("tenant")
            ?? throw new InvalidOperationException("Connection string 'tenant' is not configured."),
        builder.Configuration["Tenancy:EncryptionKey"]
            ?? throw new InvalidOperationException("Tenancy:EncryptionKey is not configured."));

// Callers authenticate with a client token (see ClientTokenHandler). This service signs and checks its own tokens.
var jwtSection = builder.Configuration.GetSection("Jwt");
builder.Services.Configure<JwtOptions>(jwtSection);
var jwtKey = jwtSection["Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Keep the token's claim names ("tenant", "client_id") as they are.
        options.MapInboundClaims = false;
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
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<ICommandHandler<ClientTokenCommand, ClientTokenResponse?>, ClientTokenHandler>();
builder.Services.AddValidatorsFromAssemblyContaining<ClientTokenCommandValidator>(includeInternalTypes: true);

builder.Services.Configure<SlowRequestOptions>(builder.Configuration.GetSection(SlowRequestOptions.Section));
builder.Services.Configure<MessageProcessingOptions>(builder.Configuration.GetSection(MessageProcessingOptions.Section));
builder.Services.AddOptions<DuplicateDetectionOptions>()
    .Bind(builder.Configuration.GetSection(DuplicateDetectionOptions.Section))
    .Validate(o => o.Window > TimeSpan.Zero, "DuplicateDetection:Window must be a positive time span.")
    .ValidateOnStart();
builder.Services.AddOptions<MessageRetentionOptions>()
    .Bind(builder.Configuration.GetSection(MessageRetentionOptions.Section))
    .Validate(o => o.Days > 0, "MessageRetention:Days must be a positive number of days.")
    .ValidateOnStart();
builder.Services.AddOpenApi();
builder.Services.AddHostedService<MessageProcessingService>();
builder.Services.AddHostedService<MessageRetentionService>();

// Parsed events go to the BRS over RabbitMQ. Without a configured broker the service still accepts and parses messages.
if (!string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("rabbitmq")))
    builder.AddRabbitMQClient("rabbitmq");
builder.Services.Configure<EventPublishingOptions>(builder.Configuration.GetSection(EventPublishingOptions.SectionName));
builder.Services.AddTextMessageParserPublishing();

var app = builder.Build();

app.UseGatewayTrust();

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SlowRequestMiddleware>();
app.UseAuthentication();
app.UseMiddleware<TenantHeaderMiddleware>();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// The token request names its tenant in the X-Tenant-Id header; every other endpoint takes it from the token.
// Its own prefix, because the gateway sends the rest of /api/** to scanner-api (which has its own /api/auth).
app.MapGroup(string.Empty).WithMetadata(RequiresTenantMetadata.Instance).MapClientTokenEndpoint(ClientTokenPath.Prefix);
app.MapTenantEndpoints();

await app.RunAsync();

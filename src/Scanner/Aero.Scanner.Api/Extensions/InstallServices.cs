using Aero.Scanner.Api.Services.BaggageMessageResolvers;
using Aero.Scanner.Api.Services.BaggageMessagesHandlers;
using Aero.Scanner.Contracts.Consts;
using Aero.Scanner.Contracts.Requests.TextMessages;
using Aero.Scanner.Api.Services;
using Aero.Scanner.Domain.Enums;
using Aero.Shared.Application;
using Aero.Shared.Application.Commands.RolePermissions;
using Aero.Shared.Application.Commands.Roles;
using Aero.Shared.Application.Handlers.RolePermissions;
using Aero.Shared.Application.Handlers.Roles;
using Aero.Shared.Application.Queries.RolePermissions;
using Aero.Shared.Application.Queries.Roles;
using Aero.Shared.Application.Services;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace Aero.Scanner.Api.Extensions;

public static class InstallServices
{
    // Validates the tokens issued by the Shared login (Jwt:Key, Jwt:Issuer, Jwt:Audience) and defines the Scanner policies.
    // They rely on the company_type claim added by ScannerLoginClaimsProvider.
    public static IServiceCollection AddAeroScanJwtAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var key = configuration["Jwt:Key"]
            ?? throw new InvalidOperationException("Jwt:Key is not configured.");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = configuration["Jwt:Issuer"],
                    ValidateAudience = true,
                    ValidAudience = configuration["Jwt:Audience"],
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(ScannerPolicies.BaggageAgent, p =>
            {
                p.RequireRole(SystemDefinedRoles.BaggageAgent);
                p.RequireClaim(ScannerClaimTypes.CompanyType, CompanyType.HandlingAgent.ToString());
            })
            .AddPolicy(ScannerPolicies.RamSupervisor, p =>
            {
                p.RequireRole(SystemDefinedRoles.RamSupervisor);
                p.RequireClaim(ScannerClaimTypes.CompanyType, CompanyType.HandlingAgent.ToString());
            })
            .AddPolicy(ScannerPolicies.AirportOperator, p =>
            {
                p.RequireRole(SystemDefinedRoles.Admin);
                p.RequireClaim(ScannerClaimTypes.CompanyType, CompanyType.AirportOperator.ToString());
            })
            .AddPolicy(ScannerPolicies.AirportOrRamp, p => p.RequireAssertion(ctx =>
            {
                var companyType = ctx.User.FindFirst(ScannerClaimTypes.CompanyType)?.Value;
                return (ctx.User.IsInRole(SystemDefinedRoles.Admin) &&
                        companyType == CompanyType.AirportOperator.ToString())
                    || (ctx.User.IsInRole(SystemDefinedRoles.RamSupervisor) &&
                        companyType == CompanyType.HandlingAgent.ToString());
            }))
            .AddPolicy(ScannerPolicies.AnyRole, p => p.RequireAssertion(ctx =>
                ctx.User.IsInRole(SystemDefinedRoles.Admin) ||
                ctx.User.IsInRole(SystemDefinedRoles.RamSupervisor) ||
                ctx.User.IsInRole(SystemDefinedRoles.BaggageAgent)));

        return services;
    }

    // Role and permission handlers from Shared (AddUserManagement registers the user handlers) and the company claims.
    public static IServiceCollection AddScannerIdentity(this IServiceCollection services)
    {
        services.AddScoped<IQueryHandler<GetRolesQuery, IReadOnlyList<RoleResponse>>, GetRolesQueryHandler>();
        services.AddScoped<IQueryHandler<GetRoleQuery, RoleResponse?>, GetRoleQueryHandler>();
        services.AddScoped<ICommandHandler<CreateRoleCommand, RoleResponse>, CreateRoleCommandHandler>();
        services.AddScoped<ICommandHandler<UpdateRoleCommand, RoleResponse?>, UpdateRoleCommandHandler>();
        services.AddScoped<ICommandHandler<DeleteRoleCommand, DeleteRoleResult>, DeleteRoleCommandHandler>();
        services.AddScoped<IQueryHandler<GetRolePermissionsQuery, IReadOnlyList<string>>, GetRolePermissionsQueryHandler>();
        services.AddScoped<ICommandHandler<SetRolePermissionsCommand, SetRolePermissionsResult>, SetRolePermissionsCommandHandler>();
        services.AddScoped<ILoginClaimsProvider, ScannerLoginClaimsProvider>();
        return services;
    }

    public static IServiceCollection InstallMessageHandlers(this IServiceCollection services)
    {
        // Scoped: the handlers use the scoped DbContext.
        services.AddScoped<IBaggageMessageHandler<TextMessageDepartureBagRequest>, BaggageBsmMessageServiceHandler>();
        services.AddScoped<IBaggageMessageHandler<TextMessageDepartureBagChgRequest>, BaggageChgMessageServiceHandler>();
        services.AddScoped<IBaggageMessageHandler<TextMessageDepartureBagDeleteRequest>, BaggageDeleteMessageServiceHandler>();
        services.AddScoped<IBaggageMessageHandler<TextMessageBcmRequest>, BaggageBcmMessageServiceHandler>();
        services.AddScoped<IBaggageMessageHandler<TextMessageBumRequest>, BaggageBumMessageServiceHandler>();

        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageDepartureBagRequest>, BaggageMessageHandlerResolver<TextMessageDepartureBagRequest>>();
        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageDepartureBagChgRequest>, BaggageMessageHandlerResolver<TextMessageDepartureBagChgRequest>>();
        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageDepartureBagDeleteRequest>, BaggageMessageHandlerResolver<TextMessageDepartureBagDeleteRequest>>();
        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageBcmRequest>, BaggageMessageHandlerResolver<TextMessageBcmRequest>>();
        services.AddScoped<IBaggageMessageHandlerResolver<TextMessageBumRequest>, BaggageMessageHandlerResolver<TextMessageBumRequest>>();

        return services;
    }
}

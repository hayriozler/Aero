using Aero.Shared.Application;
using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Application.Handlers.Logins;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Services;
using Aero.Shared.Contracts.Responses;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Text;

namespace Aero.Shared.WebUtilities.DependencyInjections;

public static class AuthServiceCollectionExtensions
{
    // What MapAuthEndpoints needs. The app still registers IDataStoreContext and ITenantContext.
    public static IServiceCollection AddSharedAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection("Jwt"))
            .Validate(o => Encoding.UTF8.GetByteCount(o.Key) >= 32, "Jwt:Key must be at least 32 bytes (256 bits).")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Issuer), "Jwt:Issuer is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Audience), "Jwt:Audience is required.")
            .Validate(o => o.ExpiryMinutes is >= 1 and <= 1440, "Jwt:ExpiryMinutes must be between 1 and 1440.")
            .ValidateOnStart();
        services.AddMemoryCache();
        services.TryAddScoped<IPasswordHasherService, PasswordHasherService>();
        services.TryAddScoped<IJwtTokenService, JwtTokenService>();
        services.TryAddScoped<IAeroConfigManager, AeroConfigManager>();
        services.TryAddScoped<IRefreshTokenRevoker, RefreshTokenRevoker>();
        services.TryAddScoped<LoginSession>();
        services.TryAddScoped<ICommandHandler<LoginCommand, LoginResponse?>, LoginCommandHandler>();
        services.TryAddScoped<ICommandHandler<RefreshTokenCommand, LoginResponse?>, RefreshTokenCommandHandler>();
        return services;
    }
}

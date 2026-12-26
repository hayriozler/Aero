using System.Net.Http.Headers;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Services;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Aero.TextMessageParser.Api.Tenancy;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Aero.TextMessageParser.Api.Tests.Infrastructure;

internal sealed class ApiFactory(bool removeProcessingService, string? postgresConnectionString = null) : WebApplicationFactory<Program>
{
    public const string TenantId = "test";
    public const string ClientId = "Aero.Test";
    public const string ClientSecret = "test-secret";

    private readonly string _dbName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:tenant", "Host=localhost;Database=tenant-not-used");
        builder.UseSetting("Tenancy:EncryptionKey", Convert.ToBase64String(new byte[32]));
        builder.UseSetting("Jwt:Key", "test-signing-key-test-signing-key-test-signing-key");
        builder.UseSetting("Jwt:Issuer", "test");
        builder.UseSetting("Jwt:Audience", "test");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ITenantStore>();
            services.AddSingleton<ITenantStore, FakeTenantStore>();
            services.RemoveAll<IClientAppManager>();
            services.AddSingleton<IClientAppManager, FakeClientAppManager>();

            services.RemoveAll<TextMessageParserDbContext>();
            services.RemoveAll<DbContextOptions<TextMessageParserDbContext>>();
            foreach (var d in services.Where(d => d.ServiceType.IsGenericType && d.ServiceType.Name.StartsWith("IDbContextOptionsConfiguration") && d.ServiceType.GenericTypeArguments[0] == typeof(TextMessageParserDbContext)).ToList())
                services.Remove(d);
            if (postgresConnectionString is null)
            {
                services.AddSingleton(_ => new DbContextOptionsBuilder<TextMessageParserDbContext>().UseInMemoryDatabase(_dbName).Options);
                services.AddScoped<TextMessageParserDbContext, TestParserDbContext>();
            }
            else
            {
                // The production context on a real PostgreSQL database (tests that need real unique indexes and ExecuteUpdate).
                services.AddSingleton(_ => new DbContextOptionsBuilder<TextMessageParserDbContext>().UseNpgsql(postgresConnectionString).Options);
                services.AddScoped<TextMessageParserDbContext>();
            }
            // Tests call the purge themselves.
            foreach (var d in services.Where(d => d.ServiceType == typeof(IHostedService)
                         && d.ImplementationType == typeof(MessageRetentionService)).ToList())
                services.Remove(d);
            if (removeProcessingService)
            {
                foreach (var d in services.Where(d => d.ServiceType == typeof(IHostedService)
                             && d.ImplementationType == typeof(MessageProcessingService)).ToList())
                    services.Remove(d);
            }
        });
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add(TenantHeaderMiddleware.TenantHeader, TenantId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(TenantId));
    }

    // A client token signed with the test key, as /api/textparser-auth/client-token would issue it.
    public string CreateToken(string tenantId)
    {
        var jwt = Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var (token, _) = Services.GetRequiredService<IJwtTokenService>().GenerateToken(new JwtOptions
        {
            Key = jwt.Key,
            Issuer = jwt.Issuer,
            Audience = jwt.Audience,
            ExpiryMinutes = 5,
            TenantId = tenantId,
            User = User.Create(ClientId, passwordHash: string.Empty, realName: ClientId),
        });
        return token;
    }

    private sealed class FakeClientAppManager : IClientAppManager
    {
        public Task<bool> VerifyAsync(string tenantId, string clientId, string clientSecret, CancellationToken ct) =>
            Task.FromResult(tenantId == TenantId && clientId == ClientId && clientSecret == ClientSecret);
    }

    private sealed class FakeTenantStore : ITenantStore
    {
        private static readonly TenantInfo _tenant = new(TenantId, "Test", "IST", true,
            [new TenantInterfaceInfo(TenantInterfaceSettingConst.TextParserInterfaceCodeKey,
                [new TenantInterfaceSettingInfo(TenantInterfaceSettingConst.TextParserConnectionStringKey, "Host=localhost;Database=not-used")])]);

        public Task<TenantInfo?> FindAsync(string tenantId, CancellationToken ct = default) =>
            Task.FromResult(string.Equals(tenantId, TenantId, StringComparison.OrdinalIgnoreCase) ? _tenant : null);

        public Task<IReadOnlyList<TenantInfo>> GetActiveTenantsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TenantInfo>>([_tenant]);

        public void Invalidate() { }
    }
}

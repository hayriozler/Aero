using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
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

namespace Aero.TextMessageParser.Api.Tests.Infrastructure;

internal sealed class ApiFactory(bool removeProcessingService) : WebApplicationFactory<Program>
{
    public const string TenantId = "test";

    private readonly string _dbName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:tenant", "Host=localhost;Database=tenant-not-used");
        builder.UseSetting("Tenancy:EncryptionKey", Convert.ToBase64String(new byte[32]));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ITenantStore>();
            services.AddSingleton<ITenantStore, FakeTenantStore>();

            services.RemoveAll<TextMessageParserDbContext>();
            services.RemoveAll<DbContextOptions<TextMessageParserDbContext>>();
            foreach (var d in services.Where(d => d.ServiceType.IsGenericType && d.ServiceType.Name.StartsWith("IDbContextOptionsConfiguration") && d.ServiceType.GenericTypeArguments[0] == typeof(TextMessageParserDbContext)).ToList())
                services.Remove(d);
            services.AddSingleton(_ => new DbContextOptionsBuilder<TextMessageParserDbContext>().UseInMemoryDatabase(_dbName).Options);
            services.AddScoped<TextMessageParserDbContext, TestParserDbContext>();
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

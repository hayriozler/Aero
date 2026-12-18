using Aero.Shared.Application.Commands.Logins;
using Aero.Shared.Application.Handlers.Logins;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Aero.Shared.Infrastructure.Services;
using Microsoft.Extensions.Options;
using System.IdentityModel.Tokens.Jwt;

namespace Aero.Fids.Tests;

/// <summary>
/// The client-credentials token is how Aero.Fids loads its boards from the Flight API.
/// These tests run the real handler and the real token service and decode the token.
/// </summary>
public class ClientTokenTests
{
    private const string _tenantId = "LTBA";
    private const string _secret = "s3cret";

    [Fact]
    public async Task Valid_Fids_credentials_give_a_token_with_the_FidsService_role_and_the_tenant()
    {
        var response = await CreateHandler().HandleAsync(new ClientTokenCommand(ClientAppRoles.FidsClientId, _secret), TestContext.Current.CancellationToken);

        Assert.NotNull(response);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(response.Token);

        Assert.Equal("test-issuer", token.Issuer);
        Assert.Contains("test-audience", token.Audiences);
        Assert.Equal(ClientAppRoles.FidsClientId, token.Claims.First(c => c.Type == JwtRegisteredClaimNames.UniqueName).Value);
        Assert.Equal(_tenantId, token.Claims.First(c => c.Type == "tenant").Value);
        Assert.Equal(ClientAppRoles.FidsClientId, token.Claims.First(c => c.Type == "client_id").Value);
        Assert.Equal([ClientAppRoles.FidsServiceRole], token.Claims.Where(c => c.Type == "role").Select(c => c.Value));
        Assert.Equal("Africa/Nairobi", response.TimeZone);
    }

    [Fact]
    public async Task A_wrong_secret_gives_no_token()
    {
        var response = await CreateHandler().HandleAsync(new ClientTokenCommand(ClientAppRoles.FidsClientId, "wrong"), TestContext.Current.CancellationToken);

        Assert.Null(response);
    }

    [Fact]
    public async Task A_verified_client_without_a_role_mapping_gets_a_token_with_no_roles()
    {
        var response = await CreateHandler(knownClient: "Other.App").HandleAsync(new ClientTokenCommand("Other.App", _secret), TestContext.Current.CancellationToken);

        Assert.NotNull(response);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(response.Token);
        Assert.DoesNotContain(token.Claims, c => c.Type == "role");
    }

    private static ClientTokenCommandHandler CreateHandler(string knownClient = ClientAppRoles.FidsClientId) =>
        new(
            new FakeClientApps(knownClient),
            new JwtTokenService(),
            new FakeTenant(),
            new FakeConfig(),
            Options.Create(new JwtOptions
            {
                Key = "test-signing-key-that-is-at-least-32-bytes-long",
                Issuer = "test-issuer",
                Audience = "test-audience",
                ExpiryMinutes = 30
            }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ClientTokenCommandHandler>.Instance);

    private sealed class FakeClientApps(string knownClient) : IClientAppManager
    {
        public Task<bool> VerifyAsync(string tenantId, string clientId, string clientSecret, CancellationToken ct) =>
            Task.FromResult(tenantId == _tenantId && clientId == knownClient && clientSecret == _secret);
    }

    private sealed class FakeTenant : ITenantContext
    {
        public string TenantId => ClientTokenTests._tenantId;
        public IReadOnlyList<TenantInterfaceInfo> Interfaces => [];
        public string? GetSettingValue(string key) => null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public static string HomeAirportCode => "ZMB";
        public bool IsResolved => true;
        public void Set(TenantInfo tenant) { }
    }

    private sealed class FakeConfig : IAeroConfigManager
    {
        public Task<string?> GetAsync(string configurationName, CancellationToken ct) => Task.FromResult<string?>(null);
        public Task<int> GetIntAsync(string configurationName, int fallback, CancellationToken ct) => Task.FromResult(fallback);
        public Task SetAsync(string configurationName, string value, CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyDictionary<string, string>> GetByPrefixAsync(string prefix, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["TimeZone"] = "Africa/Nairobi" });
    }
}

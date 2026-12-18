using System.Net;
using Aero.ServiceDefaults;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Aero.Gateway.Tests;

/// <summary>The shared-secret header: what an API accepts, what it leaves open, and what the gateway sends.</summary>
public sealed class GatewayTrustTests
{
    private const string _secret = "test-secret-value-0123456789";
    private const string _header = GatewayTrustSettings.HeaderName;

    [Fact]
    public async Task Missing_header_is_403_with_empty_body()
    {
        await using var api = await StartApiAsync();
        var response = await api.Client.GetAsync("/tenant1/api/flights", CancellationToken.None);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("")]
    [InlineData(_secret + "x")]
    [InlineData("test-secret-value-012345678")]
    public async Task Wrong_header_is_403(string value)
    {
        await using var api = await StartApiAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/tenant1/api/flights");
        request.Headers.TryAddWithoutValidation(_header, value);

        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.SendAsync(request, CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task Repeated_header_is_403()
    {
        await using var api = await StartApiAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/tenant1/api/flights");
        request.Headers.TryAddWithoutValidation(_header, [_secret, _secret]);

        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.SendAsync(request, CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task Correct_header_passes()
    {
        await using var api = await StartApiAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/tenant1/api/flights");
        request.Headers.TryAddWithoutValidation(_header, _secret);

        var response = await api.Client.SendAsync(request, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("reached", await response.Content.ReadAsStringAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/alive")]
    public async Task Health_endpoints_need_no_header(string path)
    {
        await using var api = await StartApiAsync();
        Assert.Equal(HttpStatusCode.OK, (await api.Client.GetAsync(path, CancellationToken.None)).StatusCode);
    }

    [Theory]
    [InlineData("/_blazor/negotiate")]
    [InlineData("/css/site")]
    [InlineData("/hubs/board")]
    [InlineData("/Login")]
    public async Task Paths_outside_the_protected_prefixes_are_unaffected(string path)
    {
        await using var api = await StartApiAsync(protectedPrefixes: ["/api"]);
        Assert.Equal(HttpStatusCode.OK, (await api.Client.GetAsync(path, CancellationToken.None)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.GetAsync("/api/users", CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task Switch_off_lets_everything_through()
    {
        await using var api = await StartApiAsync(require: "false", secret: null);
        Assert.Equal(HttpStatusCode.OK, (await api.Client.GetAsync("/tenant1/api/flights", CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task Production_default_is_on_and_refuses_to_start_without_a_secret()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await StartApiAsync(require: null, secret: null));
        await using var api = await StartApiAsync(require: null, secret: _secret);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.GetAsync("/x", CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task On_without_secret_refuses_to_start_even_in_development()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await StartApiAsync(require: "true", secret: null, environment: "Development"));
    }

    [Fact]
    public async Task Development_default_is_off_without_a_secret()
    {
        await using var api = await StartApiAsync(require: null, secret: null, environment: "Development");
        Assert.Equal(HttpStatusCode.OK, (await api.Client.GetAsync("/x", CancellationToken.None)).StatusCode);
    }

    [Fact]
    public async Task A_rejection_logs_one_warning_without_the_secret_and_limits_repeats()
    {
        var logs = new List<(LogLevel Level, string Message)>();
        await using var api = await StartApiAsync(logs: logs);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/t/api/flights?token=abc");
        request.Headers.TryAddWithoutValidation(_header, "guess-" + _secret);
        for (var i = 0; i < 5; i++)
            await api.Client.SendAsync(request.Clone(), CancellationToken.None);

        var warnings = logs.Where(l => l.Level == LogLevel.Warning).ToList();
        Assert.Single(warnings);
        Assert.Contains("/t/api/flights", warnings[0].Message);
        Assert.DoesNotContain(_secret, warnings[0].Message);
        Assert.DoesNotContain("guess-", warnings[0].Message);
        Assert.DoesNotContain("abc", warnings[0].Message);
    }

    [Fact]
    public async Task Gateway_replaces_a_header_the_client_sent_with_the_secret()
    {
        await using var gateway = await StartGatewayAsync(_secret);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/flight/LTBA/api/flights");
        request.Headers.TryAddWithoutValidation(_header, "forged");

        var response = await gateway.Client.SendAsync(request, CancellationToken.None);
        Assert.Equal(_secret, await response.Content.ReadAsStringAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Gateway_adds_the_secret_when_the_client_sent_none()
    {
        await using var gateway = await StartGatewayAsync(_secret);
        var response = await gateway.Client.GetAsync("/api/companies", CancellationToken.None);
        Assert.Equal(_secret, await response.Content.ReadAsStringAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Gateway_without_a_secret_still_removes_a_client_supplied_header()
    {
        await using var gateway = await StartGatewayAsync(secret: null);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/flight/LTBA/api/flights");
        request.Headers.TryAddWithoutValidation(_header, "forged");

        var response = await gateway.Client.SendAsync(request, CancellationToken.None);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync(CancellationToken.None));
    }

    // The gateway reads the same settings through AddGatewayTrust, so it also refuses to start in Production without a secret.
    [Fact]
    public void Settings_default_to_on_in_production_and_throw_without_a_secret()
    {
        var empty = new ConfigurationBuilder().Build();
        Assert.Throws<InvalidOperationException>(() => GatewayTrustSettings.From(empty, WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "Production" }).Environment));
    }

    private static async Task<Api> StartApiAsync(
        string? require = "true", string? secret = _secret, string environment = "Production",
        IReadOnlyCollection<string>? protectedPrefixes = null, List<(LogLevel, string)>? logs = null)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var values = new Dictionary<string, string?>();
        if (require is not null) values["Gateway:RequireHeader"] = require;
        if (secret is not null) values["Gateway:SharedSecret"] = secret;
        builder.Configuration.AddInMemoryCollection(values);
        if (logs is not null)
            builder.Logging.AddProvider(new CaptureProvider(logs));
        builder.AddGatewayTrust();

        var app = builder.Build();
        app.UseGatewayTrust(protectedPrefixes);
        app.MapFallback(() => Results.Text("reached"));
        await app.StartAsync();
        return new Api(app, new HttpClient { BaseAddress = new Uri(app.Urls.First()) });
    }

    private static async Task<GatewayRun> StartGatewayAsync(string? secret)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var backend = builder.Build();
        // Answers with the header value it received, so the test sees exactly what reached the API.
        backend.MapFallback((HttpContext context) => Results.Text(context.Request.Headers[_header].ToString()));
        await backend.StartAsync();

        var address = backend.Urls.First();
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("Logging:File:Enabled", "false");
            if (secret is not null) host.UseSetting("Gateway:SharedSecret", secret);
            foreach (var (cluster, destination) in new[]
                     { ("scannerCluster", "scanner-api"), ("flightCluster", "flight-api"), ("fidsCluster", "fids-service"), ("textMessagesCluster", "textmessageparser-api") })
                host.UseSetting($"ReverseProxy:Clusters:{cluster}:Destinations:{destination}:Address", address);
        });
        return new GatewayRun(factory, backend, factory.CreateClient());
    }

    private sealed class Api(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.DisposeAsync();
        }
    }

    private sealed class GatewayRun(WebApplicationFactory<Program> factory, WebApplication backend, HttpClient client) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await factory.DisposeAsync();
            await backend.DisposeAsync();
        }
    }

    private sealed class CaptureProvider(List<(LogLevel, string)> logs) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(logs, categoryName);

        public void Dispose() { }

        private sealed class CaptureLogger(List<(LogLevel, string)> logs, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (category == "Aero.GatewayTrust")
                    lock (logs) logs.Add((logLevel, formatter(state, exception)));
            }
        }
    }
}

internal static class RequestCloneExtensions
{
    public static HttpRequestMessage Clone(this HttpRequestMessage source)
    {
        var copy = new HttpRequestMessage(source.Method, source.RequestUri);
        foreach (var header in source.Headers)
            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        return copy;
    }
}

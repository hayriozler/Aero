using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Aero.Gateway.Tests;

/// <summary>
/// Starts the real gateway in memory against four fake backends and checks where each request ends up.
/// The routes live in appsettings.json, so these tests guard the configuration itself.
/// </summary>
public sealed class RoutingTests : IAsyncLifetime
{
    private readonly Dictionary<string, WebApplication> _backends = [];
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        var addresses = new Dictionary<string, string?>();
        foreach (var (cluster, destination) in new[]
        {
            ("scannerCluster", "scanner-api"),
            ("flightCluster", "flight-api"),
            ("fidsCluster", "fids-service"),
            ("textMessagesCluster", "textmessageparser-api"),
        })
        {
            var backend = await StartBackendAsync(cluster);
            _backends[cluster] = backend;
            addresses[$"ReverseProxy:Clusters:{cluster}:Destinations:{destination}:Address"] = backend.Urls.First();
        }

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(addresses)));
        _client = _factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        foreach (var backend in _backends.Values)
            await backend.DisposeAsync();
    }

    [Theory]
    [InlineData("/api/companies", "scannerCluster", "/api/companies")]
    [InlineData("/api/auth/login", "scannerCluster", "/api/auth/login")]
    [InlineData("/api/departure/flights/12", "scannerCluster", "/api/departure/flights/12")]
    [InlineData("/api/textmessages", "textMessagesCluster", "/api/textmessages")]
    [InlineData("/api/parsedmessages/consumed", "textMessagesCluster", "/api/parsedmessages/consumed")]
    [InlineData("/api/parsedflights", "textMessagesCluster", "/api/parsedflights")]
    [InlineData("/api/arrivalbaggageevents/consumed", "textMessagesCluster", "/api/arrivalbaggageevents/consumed")]
    [InlineData("/api/flightevents/consumed", "textMessagesCluster", "/api/flightevents/consumed")]
    [InlineData("/api/textparser-auth/client-token", "textMessagesCluster", "/api/textparser-auth/client-token")]
    [InlineData("/flight/LTBA/api/flights", "flightCluster", "/LTBA/api/flights")]
    [InlineData("/flight/LTBA/api/auth/client-token", "flightCluster", "/LTBA/api/auth/client-token")]
    [InlineData("/fids/api/users", "fidsCluster", "/api/users")]
    public async Task A_request_goes_to_the_right_backend_with_the_right_path(string requestPath, string expectedCluster, string expectedBackendPath)
    {
        var response = await _client.GetAsync(requestPath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var seen = await ReadAsync(response);
        Assert.Equal(expectedCluster, seen.Backend);
        Assert.Equal(expectedBackendPath, seen.Path);
    }

    [Fact]
    public async Task The_query_string_and_the_authorization_header_reach_the_backend()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/flight/LTBA/api/flights?fromDate=2026-12-02&page=2");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "abc.def.ghi");

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        var seen = await ReadAsync(response);
        Assert.Equal("?fromDate=2026-12-02&page=2", seen.Query);
        Assert.Equal("Bearer abc.def.ghi", seen.Authorization);
    }

    [Fact]
    public async Task A_post_body_reaches_the_backend()
    {
        var response = await _client.PostAsync(
            "/flight/LTBA/api/auth/client-token",
            new StringContent("{\"clientId\":\"Aero.Fids\"}", System.Text.Encoding.UTF8, "application/json"),
            CancellationToken.None);

        var seen = await ReadAsync(response);
        Assert.Equal("POST", seen.Method);
        Assert.Equal("{\"clientId\":\"Aero.Fids\"}", seen.Body);
    }

    [Theory]
    [InlineData("/nothing-here")]
    [InlineData("/apiary")]
    public async Task A_path_that_no_route_matches_is_not_found(string requestPath)
    {
        var response = await _client.GetAsync(requestPath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<WebApplication> StartBackendAsync(string name)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.MapFallback(async (HttpContext context) =>
        {
            using var reader = new StreamReader(context.Request.Body);
            var body = await reader.ReadToEndAsync();
            return Results.Json(new Seen(
                name, context.Request.Method, context.Request.Path.Value ?? "", context.Request.QueryString.Value ?? "",
                context.Request.Headers.Authorization.ToString(), body));
        });
        await app.StartAsync();
        return app;
    }

    private static async Task<Seen> ReadAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(CancellationToken.None);
        return JsonSerializer.Deserialize<Seen>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The backend returned no body: " + json);
    }

    private sealed record Seen(string Backend, string Method, string Path, string Query, string Authorization, string Body);
}

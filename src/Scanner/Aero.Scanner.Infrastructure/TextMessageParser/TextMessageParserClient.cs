using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using Aero.Scanner.Application.TextMessages;
using Aero.TextMessageParser.Contracts.Responses;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.Infrastructure.TextMessageParser;

/// <summary>
/// Typed HttpClient of the Text Message Parser API. It logs in per tenant with the client-credentials token endpoint of the parser
/// (the token names the tenant), keeps the token until shortly before it expires and logs in again after a 401. Retries and timeouts
/// of the HTTP calls come from the standard resilience handler the service defaults put on every HttpClient; a POST is never
/// retried by it, which is safe because acknowledging twice changes nothing.
/// </summary>
public sealed class TextMessageParserClient(HttpClient http, TextMessageParserSessions sessions) : ITextMessageParserClient
{
    public async Task<IReadOnlyList<ParsedMessageResponse>> GetBagEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct) =>
        await SendAsync<List<ParsedMessageResponse>>(tenantId, HttpMethod.Get, $"/api/parsedmessages?afterId={afterId}&limit={limit}", null, ct) ?? [];

    public async Task<IReadOnlyList<FlightEventResponse>> GetFlightEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct) =>
        await SendAsync<List<FlightEventResponse>>(tenantId, HttpMethod.Get, $"/api/flightevents?afterId={afterId}&limit={limit}", null, ct) ?? [];

    public async Task<IReadOnlyList<ArrivalBaggageEventResponse>> GetArrivalBagEventsAsync(string tenantId, long afterId, int limit, CancellationToken ct) =>
        await SendAsync<List<ArrivalBaggageEventResponse>>(tenantId, HttpMethod.Get, $"/api/arrivalbaggageevents?afterId={afterId}&limit={limit}", null, ct) ?? [];

    public async Task<int> AcknowledgeBagEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct) =>
        ids.Count == 0 ? 0 : (await SendAsync<ConsumedResponse>(tenantId, HttpMethod.Post, "/api/parsedmessages/consumed", new ConsumedRequest([.. ids]), ct))?.Updated ?? 0;

    public async Task<int> AcknowledgeFlightEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct) =>
        ids.Count == 0 ? 0 : (await SendAsync<ConsumedResponse>(tenantId, HttpMethod.Post, "/api/flightevents/consumed", new ConsumedRequest([.. ids]), ct))?.Updated ?? 0;

    public async Task<int> AcknowledgeArrivalBagEventsAsync(string tenantId, IReadOnlyCollection<long> ids, CancellationToken ct) =>
        ids.Count == 0 ? 0 : (await SendAsync<ConsumedResponse>(tenantId, HttpMethod.Post, "/api/arrivalbaggageevents/consumed", new ConsumedRequest([.. ids]), ct))?.Updated ?? 0;

    private async Task<T?> SendAsync<T>(string tenantId, HttpMethod method, string url, object? body, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var token = await sessions.GetTokenAsync(http, tenantId, ct);
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null)
                request.Content = JsonContent.Create(body);

            using var response = await http.SendAsync(request, ct);
            // The token may have been revoked or the parser restarted with another key: log in again once.
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                sessions.Invalidate(tenantId);
                continue;
            }
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(ct);
        }
    }
}

/// <summary>One client-credentials login to the parser per tenant, renewed before it expires. Singleton.</summary>
public sealed class TextMessageParserSessions(IOptions<TextMessageParserClientOptions> options, TimeProvider clock, ILogger<TextMessageParserSessions> logger)
{
    private const string _tenantHeader = "X-Tenant-Id";
    private static readonly TimeSpan _refreshMargin = TimeSpan.FromMinutes(2);
    private readonly ConcurrentDictionary<string, Session> _sessions = new(StringComparer.OrdinalIgnoreCase);

    public async Task<string> GetTokenAsync(HttpClient http, string tenantId, CancellationToken ct)
    {
        if (_sessions.TryGetValue(tenantId, out var cached) && cached.ExpiresAt - _refreshMargin > clock.GetUtcNow())
            return cached.Token;

        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.ClientSecret))
            throw new InvalidOperationException("TextMessageParser:ClientSecret is not set, so the Scanner cannot call the Text Message Parser.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/textparser-auth/client-token")
        {
            Content = JsonContent.Create(new { settings.ClientId, settings.ClientSecret })
        };
        request.Headers.Add(_tenantHeader, tenantId);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var envelope = await response.Content.ReadFromJsonAsync<Envelope>(ct);
        if (envelope?.Data is not { Token.Length: > 0 } data)
            throw new HttpRequestException("The Text Message Parser returned no token.");

        logger.LogInformation("Logged in to the Text Message Parser for tenant {TenantId}.", tenantId);
        _sessions[tenantId] = new Session(data.Token, data.ExpiresAt);
        return data.Token;
    }

    public void Invalidate(string tenantId) => _sessions.TryRemove(tenantId, out _);

    private sealed record Session(string Token, DateTimeOffset ExpiresAt);
    private sealed record Envelope(TokenData? Data);
    private sealed record TokenData(string Token, DateTimeOffset ExpiresAt);
}

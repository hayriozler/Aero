using System.Net;
using System.Net.Http.Headers;

namespace Aero.Scanner.Mobile.Services;

/// <summary>Adds the bearer token and, on a 401, refreshes it once and replays the request.</summary>
public sealed class AuthHandler(AuthService auth) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        // Buffer the body up front: a request can only be replayed if its content can be read twice.
        if (request.Content is not null) await request.Content.LoadIntoBufferAsync(ct);

        var token = await auth.GetAccessTokenAsync(ct);
        using var first = await CloneAsync(request, ct);
        if (token is not null) first.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await base.SendAsync(first, ct);
        if (response.StatusCode != HttpStatusCode.Unauthorized || token is null) return response;

        // The token was rejected (expired early, or revoked). Try the refresh token once.
        var outcome = await auth.RefreshAsync(token, ct);
        if (outcome != AuthService.RefreshOutcome.Refreshed) return response;

        response.Dispose();
        var fresh = await auth.GetAccessTokenAsync(ct);
        var retry = await CloneAsync(request, ct);
        if (fresh is not null) retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", fresh);
        return await base.SendAsync(retry, ct);
    }

    private static async Task<HttpRequestMessage> CloneAsync(HttpRequestMessage source, CancellationToken ct)
    {
        var clone = new HttpRequestMessage(source.Method, source.RequestUri) { Version = source.Version };
        foreach (var h in source.Headers) clone.Headers.TryAddWithoutValidation(h.Key, h.Value);

        if (source.Content is not null)
        {
            var bytes = await source.Content.ReadAsByteArrayAsync(ct);
            clone.Content = new ByteArrayContent(bytes);
            foreach (var h in source.Content.Headers) clone.Content.Headers.TryAddWithoutValidation(h.Key, h.Value);
        }
        return clone;
    }
}

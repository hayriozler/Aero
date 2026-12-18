using Microsoft.Extensions.Logging;
using System.Net;

namespace Aero.ServiceDefaults;

/// <summary>
/// Logs calls to other services (the gateway, the Flight API) that fail: no answer, a server error, 401, 403 or 429.
/// One line per call after the retries, with method, host and path only. The query string, the headers (the bearer token) and
/// the bodies are never logged. 400, 404 and 409 are normal answers of the API and stay quiet.
/// </summary>
internal sealed class HttpFailureLoggingHandler(ILoggerFactory loggerFactory) : DelegatingHandler
{
    private readonly ILogger _logger = loggerFactory.CreateLogger("Aero.Http.Client");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Call {Method} {Target} failed without an answer: {Error}", request.Method, Describe(request.RequestUri), ex.GetType().Name);
            throw;
        }

        var status = response.StatusCode;
        if ((int)status >= 500 || status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            _logger.LogWarning("Call {Method} {Target} returned {StatusCode}", request.Method, Describe(request.RequestUri), (int)status);

        return response;
    }

    private static string Describe(Uri? uri) => uri is null ? "(no address)" : uri.GetLeftPart(UriPartial.Path);
}

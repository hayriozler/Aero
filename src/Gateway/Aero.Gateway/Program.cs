using Aero.ServiceDefaults;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// The gateway only routes. Every backend validates its own tokens with the shared auth, and that is the
// security boundary, so the gateway holds no signing keys and passes the Authorization header through.

// ── Rate limiting ───────────────────────────────────────────────────────
// One bucket per client address, so one noisy caller cannot use up the limit of everyone else.
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("api", httpContext => RateLimitPartition.GetSlidingWindowLimiter(
        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new SlidingWindowRateLimiterOptions
        {
            Window = TimeSpan.FromMinutes(1),
            SegmentsPerWindow = 6,
            PermitLimit = 300,
            QueueLimit = 50,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        }));

    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

// ── YARP reverse proxy ──────────────────────────────────────────────────
// Routes and clusters are in appsettings.json. Destinations are Aspire service names.
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver();

var app = builder.Build();

app.MapDefaultEndpoints();

// Log every request that passes through the gateway. The query string is left out: it can carry tokens or personal data.
var gatewayLogger = app.Services.GetRequiredService<ILogger<Program>>();

app.Use(async (ctx, next) =>
{
    var start = TimeProvider.System.GetTimestamp();
    await next(ctx);
    var elapsed = TimeProvider.System.GetElapsedTime(start);

    gatewayLogger.LogInformation(
        "[{Method}] {Path} → {StatusCode} in {ElapsedMs}ms",
        ctx.Request.Method,
        ctx.Request.Path.ToString(),
        ctx.Response.StatusCode,
        (long)elapsed.TotalMilliseconds);
});

// Rate limiting runs before routing so rejected calls never reach a backend.
app.UseRateLimiter();

app.MapReverseProxy();

app.Run();

// Lets tests start the gateway in memory.
public partial class Program;

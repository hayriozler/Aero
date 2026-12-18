using Aero.ServiceDefaults;
using Aero.Shared.Application.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text.Json;

namespace Aero.Flight.Tests;

public sealed class FileLoggingTests : IDisposable
{
    private const string _password = "Sup3r-S3cret-Pw!";
    private const string _bearer = "eyJhbGciOiJIUzI1NiJ9.payload-secret.signature-secret";
    private const string _querySecret = "query-secret-value";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "aero-log-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private async Task<WebApplication> StartAsync(Dictionary<string, string?> settings, Action<WebApplication>? map = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddAeroFileLogging("test-svc");

        var app = builder.Build();
        app.UseAeroRequestLogging();
        map?.Invoke(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static async Task StopAsync(WebApplication app)
    {
        await app.StopAsync(TestContext.Current.CancellationToken);
        await app.DisposeAsync();
    }

    private string ReadLog()
    {
        var files = Directory.GetFiles(_dir, "test-svc-*.log");
        Assert.NotEmpty(files);
        return string.Concat(files.Select(f =>
        {
            using var stream = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }));
    }

    [Fact]
    public async Task Login_post_and_authorization_header_never_reach_the_log()
    {
        var app = await StartAsync(new() { ["Logging:File:Path"] = _dir, ["Logging:LogLevel:Default"] = "Trace" }, a =>
        {
            a.MapPost("/login", async (HttpContext ctx, ILoggerFactory loggers) =>
            {
                var form = await ctx.Request.ReadFormAsync();
                loggers.CreateLogger("Login").LogWarning("Failed login for user {Username}", form["username"].ToString());
                return Results.Redirect("/login?error=1");
            });
            a.MapGet("/boom", (Func<string>)(() => throw new InvalidOperationException("boom")));
        });

        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(app.Urls.First()) };
        using var post = new HttpRequestMessage(HttpMethod.Post, $"/login?token={_querySecret}")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["username"] = "alice", ["password"] = _password })
        };
        post.Headers.TryAddWithoutValidation("Authorization", "_bearer " + _bearer);
        post.Headers.TryAddWithoutValidation("Cookie", "session=cookie-secret-value");
        await http.SendAsync(post, TestContext.Current.CancellationToken);
        await http.GetAsync($"/boom?token={_querySecret}", TestContext.Current.CancellationToken);
        await StopAsync(app);

        var log = ReadLog();
        Assert.Contains("Failed login for user \\\"alice\\\"", log);
        Assert.Contains("\"Method\":\"POST\",\"Path\":\"/login\",\"StatusCode\":302", log);
        Assert.Contains("InvalidOperationException", log);
        Assert.DoesNotContain(_password, log);
        Assert.DoesNotContain("payload-secret", log);
        Assert.DoesNotContain("signature-secret", log);
        Assert.DoesNotContain(_querySecret, log);
        Assert.DoesNotContain("cookie-secret-value", log);
    }

    [Fact]
    public async Task Lines_are_json_with_service_tenant_trace_and_timestamp()
    {
        var app = await StartAsync(new() { ["Logging:File:Path"] = _dir });
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Test");
        using (var activity = new Activity("test").Start())
        using (logger.BeginTenantScope("ayt"))
            logger.LogInformation("hello {Thing}", "world");
        await StopAsync(app);

        var line = ReadLog().Split('\n', StringSplitOptions.RemoveEmptyEntries).Single(l => l.Contains("hello"));
        using var json = JsonDocument.Parse(line);
        var root = json.RootElement;
        Assert.Equal("hello \"world\"", root.GetProperty("@m").GetString());
        Assert.Equal("test-svc", root.GetProperty("Service").GetString());
        Assert.Equal("ayt", root.GetProperty("TenantId").GetString());
        Assert.Equal(32, root.GetProperty("@tr").GetString()!.Length);
        Assert.True(DateTimeOffset.TryParse(root.GetProperty("@t").GetString(), out _));
    }

    [Fact]
    public async Task Files_older_than_the_retention_are_deleted_and_a_big_file_rolls()
    {
        Directory.CreateDirectory(_dir);
        var old = Path.Combine(_dir, "test-svc-20200101.log");
        var recent = Path.Combine(_dir, "test-svc-20200102.log");
        File.WriteAllText(old, "{}");
        File.WriteAllText(recent, "{}");
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-40));
        File.SetLastWriteTimeUtc(recent, DateTime.UtcNow.AddDays(-5));

        var app = await StartAsync(new() { ["Logging:File:Path"] = _dir, ["Logging:File:RetentionDays"] = "30", ["Logging:File:MaxFileSizeMb"] = "1" });
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Test");
        for (var i = 0; i < 30; i++)
            logger.LogInformation("{Filler}", new string('x', 50_000));
        await StopAsync(app);

        Assert.False(File.Exists(old));
        var names = string.Join(", ", Directory.GetFiles(_dir).Select(p => Path.GetFileName(p) + ":" + new FileInfo(p).Length));
        Assert.True(Directory.GetFiles(_dir, "test-svc-????????_001.log").Length >= 1, names);
        Assert.True(Directory.GetFiles(_dir, "test-svc-????????_001.log").Length >= 1, "the 1 MB cap should have rolled the day's file");
    }

    [Fact]
    public async Task A_folder_that_cannot_be_written_does_not_stop_the_service()
    {
        Directory.CreateDirectory(_dir);
        var notAFolder = Path.Combine(_dir, "file.txt");
        File.WriteAllText(notAFolder, "x");

        var app = await StartAsync(new() { ["Logging:File:Path"] = Path.Combine(notAFolder, "logs") },
            a => a.MapGet("/ping", () => "pong"));
        using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
        Assert.Equal("pong", await http.GetStringAsync("/ping", TestContext.Current.CancellationToken));
        await StopAsync(app);
    }
}

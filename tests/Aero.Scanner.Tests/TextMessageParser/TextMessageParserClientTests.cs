using System.Net;
using Aero.Scanner.Infrastructure.TextMessageParser;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.Scanner.Application.TextMessages;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Aero.Scanner.Tests.TextMessageParser;

public class TextMessageParserClientTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? Auth, string? Tenant, string? Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add((request.Method, request.RequestUri!.PathAndQuery, request.Headers.Authorization?.Parameter,
                request.Headers.TryGetValues("X-Tenant-Id", out var t) ? t.Single() : null,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            return respond(request);
        }
    }

    private static (TextMessageParserClient Client, Handler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond, string? secret = "s3cret")
    {
        var handler = new Handler(respond);
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://parser") };
        var options = Options.Create(new TextMessageParserClientOptions { ClientSecret = secret });
        var sessions = new TextMessageParserSessions(options, TimeProvider.System, NullLogger<TextMessageParserSessions>.Instance);
        return (new TextMessageParserClient(http, sessions), handler);
    }

    private static HttpResponseMessage Token(string token) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new { data = new { token, expiresAt = DateTimeOffset.UtcNow.AddHours(1), timeZone = "UTC" } })
    };

    [Fact(DisplayName = "The client logs in once per tenant with the client app, sends the token, and reads the bag and flight feeds")]
    public async Task Logs_in_once_and_reads_the_feeds()
    {
        var (client, handler) = Create(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/textparser-auth/client-token" => Token("tok1"),
            "/api/parsedmessages" => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new[] { new { id = 7, textMessageId = 3, messageType = "BSM", bagTags = new[] { "0220123456" } } }) },
            "/api/flightevents" => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new[] { new { id = 9, messageType = "FOM", airlineCode = "LH" } }) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });

        var bags = await client.GetBagEventsAsync("ltba", 5, 50, TestContext.Current.CancellationToken);
        var flights = await client.GetFlightEventsAsync("ltba", 0, 10, TestContext.Current.CancellationToken);

        Assert.Equal(7, bags.Single().Id);
        Assert.Equal("FOM", flights.Single().MessageType);
        Assert.Single(handler.Calls, c => c.Url == "/api/textparser-auth/client-token");
        var login = handler.Calls.First();
        Assert.Equal("ltba", login.Tenant);
        Assert.Contains("Aero.Scanner.Client", login.Body);
        Assert.Contains("s3cret", login.Body);
        Assert.Contains(handler.Calls, c => c.Url == "/api/parsedmessages?afterId=5&limit=50" && c.Auth == "tok1");
        Assert.Contains(handler.Calls, c => c.Url == "/api/flightevents?afterId=0&limit=10" && c.Auth == "tok1");
    }

    [Fact(DisplayName = "A 401 makes the client log in again once and repeat the call")]
    public async Task Relogin_after_401()
    {
        var logins = 0;
        var (client, handler) = Create(r =>
        {
            if (r.RequestUri!.AbsolutePath.EndsWith("client-token"))
                return Token("tok" + ++logins);
            return r.Headers.Authorization?.Parameter == "tok1"
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Array.Empty<object>()) };
        });

        var result = await client.GetFlightEventsAsync("ltba", 0, 10, TestContext.Current.CancellationToken);

        Assert.Empty(result);
        Assert.Equal(2, logins);
        Assert.Equal("tok2", handler.Calls[^1].Auth);
    }

    [Fact(DisplayName = "A parser error is an HttpRequestException; a missing secret is reported without calling the parser")]
    public async Task Errors()
    {
        var (down, _) = Create(r => r.RequestUri!.AbsolutePath.EndsWith("client-token") ? Token("t") : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await Assert.ThrowsAsync<HttpRequestException>(() => down.GetBagEventsAsync("ltba", 0, 10, TestContext.Current.CancellationToken));

        var (unconfigured, handler) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK), secret: null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => unconfigured.GetBagEventsAsync("ltba", 0, 10, TestContext.Current.CancellationToken));
        Assert.Empty(handler.Calls);
    }

    [Fact(DisplayName = "Acknowledging posts the ids to the consumed endpoint of the right feed and returns the count; no ids make no call")]
    public async Task Acknowledges()
    {
        var (client, handler) = Create(r => r.RequestUri!.AbsolutePath.EndsWith("client-token")
            ? Token("t")
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new ConsumedResponse(2)) });

        Assert.Equal(2, await client.AcknowledgeBagEventsAsync("ltba", [1, 2], TestContext.Current.CancellationToken));
        Assert.Equal(2, await client.AcknowledgeFlightEventsAsync("ltba", [3, 4], TestContext.Current.CancellationToken));
        Assert.Equal(0, await client.AcknowledgeBagEventsAsync("ltba", [], TestContext.Current.CancellationToken));

        Assert.Contains(handler.Calls, c => c.Method == HttpMethod.Post && c.Url == "/api/parsedmessages/consumed" && c.Body!.Contains("[1,2]"));
        Assert.Contains(handler.Calls, c => c.Method == HttpMethod.Post && c.Url == "/api/flightevents/consumed" && c.Body!.Contains("[3,4]"));
        Assert.Equal(3, handler.Calls.Count); // one login and two posts; no call for the empty list
    }
    [Fact(DisplayName = "The arrival bag feed is read from /api/arrivalbaggageevents and acknowledged on its consumed endpoint")]
    public async Task Arrival_feed_and_acknowledge()
    {
        var (client, handler) = Create(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/textparser-auth/client-token" => Token("tok1"),
            "/api/arrivalbaggageevents" => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new[] { new { id = 4, messageType = "BSM", tagNumber = "0220123456", airlineCode = "LH" } }) },
            "/api/arrivalbaggageevents/consumed" => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new ConsumedResponse(1)) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });

        var events = await client.GetArrivalBagEventsAsync("ltba", 3, 20, TestContext.Current.CancellationToken);
        Assert.Equal("0220123456", events.Single().TagNumber);
        Assert.Equal(1, await client.AcknowledgeArrivalBagEventsAsync("ltba", [4], TestContext.Current.CancellationToken));
        Assert.Contains(handler.Calls, c => c.Url == "/api/arrivalbaggageevents?afterId=3&limit=20" && c.Auth == "tok1");
        Assert.Contains(handler.Calls, c => c.Method == HttpMethod.Post && c.Url == "/api/arrivalbaggageevents/consumed" && c.Body!.Contains("[4]"));
    }
}


public class TextMessageParserClientRegistrationTests
{
    [Fact(DisplayName = "AddTextMessageParserClient binds the TextMessageParser section and resolves the typed client")]
    public void Registration_resolves_the_client_with_its_options()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TextMessageParser:BaseUrl"] = "http://parser.local",
                ["TextMessageParser:ClientSecret"] = "x"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddTextMessageParserClient(configuration);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<ITextMessageParserClient>();
        var options = provider.GetRequiredService<IOptions<TextMessageParserClientOptions>>().Value;

        Assert.IsType<TextMessageParserClient>(client);
        Assert.Equal("http://parser.local", options.BaseUrl);
        Assert.Equal("Aero.Scanner.Client", options.ClientId);
        Assert.True(options.IsConfigured);
        Assert.False(new TextMessageParserClientOptions().IsConfigured);
    }
}

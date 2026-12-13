using Aero.TextMessageParser.Application;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Application.Publishing;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Extensions;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aero.Scanner.Tests.Tracking;

/// <summary>
/// Raw messages through the real parser to what it publishes: intake, parsing, the parser's own writer (on the in-memory
/// provider) and the published response.
/// </summary>
internal sealed class ParserChain : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly AsyncServiceScope _scope;

    public ParserChain()
    {
        var database = Guid.NewGuid().ToString();
        var options = new DbContextOptionsBuilder<TextMessageParserDbContext>().UseInMemoryDatabase(database).Options;
        _provider = new ServiceCollection()
            .AddLogging()
            .AddTextMessageParserApplication()
            .AddScoped<ITextMessageParserDbContext>(_ => new InMemoryParserContext(options))
            .BuildServiceProvider();
        _scope = _provider.CreateAsyncScope();
    }

    private ITextMessageParserDbContext Db => _scope.ServiceProvider.GetRequiredService<ITextMessageParserDbContext>();

    /// <summary>Parses one message and returns the events it gave, as the parser publishes them; fails when it does not parse.</summary>
    public async Task<(List<ParsedMessageResponse> Departures, List<ArrivalBaggageEventResponse> Arrivals)> SendAsync(
        string raw, DateTime receivedAtUtc)
    {
        var ct = TestContext.Current.CancellationToken;
        var (header, footer) = raw.GetMessageIdentifier();
        var message = TextMessage.Create(raw, header, footer, "test", receivedAtUtc);
        Db.TextMessages.Add(message);
        await Db.SaveChangesAsync(ct);
        var processor = _scope.ServiceProvider.GetRequiredKeyedService<IMessageProcessor>(header.RoutingKey);
        Assert.True(await processor.ProcessAsync(message, ct), "The parser refused: " + raw);
        await Db.SaveChangesAsync(ct);

        var departures = await Db.DepartureBaggageEvents.Where(e => e.TextMessageId == message.Id).OrderBy(e => e.Id).ToListAsync(ct);
        var arrivals = await Db.ArrivalBaggageEvents.Where(e => e.TextMessageId == message.Id).OrderBy(e => e.Id).ToListAsync(ct);
        return ([.. departures.Select(ParsedEventMessages.Response)], [.. arrivals.Select(ParsedEventMessages.Response)]);
    }

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
    }

    // As TestParserDbContext of the parser tests: the in-memory provider gets the parser's entities only.
    private sealed class InMemoryParserContext(DbContextOptions<TextMessageParserDbContext> options) : TextMessageParserDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(TextMessageParserDbContext).Assembly);
            foreach (var type in modelBuilder.Model.GetEntityTypes()
                         .Where(e => e.ClrType.Assembly != typeof(TextMessage).Assembly).Select(e => e.ClrType).ToList())
                modelBuilder.Ignore(type);
        }
    }
}

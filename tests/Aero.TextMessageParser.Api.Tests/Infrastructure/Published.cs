using System.Text.Json;
using Aero.Shared.Contracts.Messaging;
using Aero.TextMessageParser.Application.Publishing;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aero.TextMessageParser.Api.Tests.Infrastructure;

/// <summary>Takes what the outbox publishes, in order. <see cref="Refuse"/> stands for a broker that does not confirm.</summary>
internal sealed class CapturingPublisher : IParsedEventPublisher
{
    public List<MessageEnvelope> Messages { get; } = [];

    public Func<MessageEnvelope, bool> Refuse { get; set; } = _ => false;

    public bool IsConfigured => true;

    public Task PublishAsync(MessageEnvelope message, CancellationToken ct)
    {
        if (Refuse(message))
            throw new IOException("The broker did not confirm.");
        lock (Messages)
            Messages.Add(message);
        return Task.CompletedTask;
    }

    public List<ParsedMessageResponse> Departures => Of<ParsedMessageResponse>(MessageTypes.DepartureBaggage);

    public List<ArrivalBaggageEventResponse> Arrivals => Of<ArrivalBaggageEventResponse>(MessageTypes.ArrivalBaggage);

    public List<FlightEventResponse> Flights => Of<FlightEventResponse>(MessageTypes.FlightState);

    // Through the JSON of the message, as the receiver reads it.
    private List<T> Of<T>(string type) =>
        [.. Messages.Where(m => m.Type == type).Select(m => m.Data.Deserialize<T>(JsonSerializerOptions.Web)!)];

    /// <summary>One run of the outbox; needs PostgreSQL.</summary>
    public async Task<int> RunAsync(TextMessageParserDbContext db, int batchSize = 100)
    {
        db.ChangeTracker.Clear();
        return await new ParsedEventOutbox(db, this, NullLogger<ParsedEventOutbox>.Instance)
            .PublishAsync(ApiFactory.TenantId, batchSize, TestContext.Current.CancellationToken);
    }

    public static async Task<CapturingPublisher> PublishAllAsync(string connectionString)
    {
        await using var db = PostgresFixture.CreateContext(connectionString);
        var publisher = new CapturingPublisher();
        await publisher.RunAsync(db);
        return publisher;
    }
}

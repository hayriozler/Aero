using System.Net;
using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Contracts.Responses;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class DuplicateIntakeTests
{
    [Fact(DisplayName = "Duplicate: the same message sent N times is one TextMessages row with DuplicateCount N-1 and one bag row")]
    public async Task Resending_is_counted_not_stored()
    {
        const int N = 6;
        using var db = TestDbContextFactory.Create();
        var raw = BsmText(V, F, N1, P);
        TextMessageIntakeResultList results = [];
        for (var i = 0; i < N; i++)
            results.Add(await SendAsync(db, raw, T0.AddMinutes(i)));

        var message = await db.TextMessages.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(N - 1, message.DuplicateCount, "Every resend is counted.");
        Check.True(message.LastReceivedAt == T0.AddMinutes(N - 1), "The last receipt time follows the resends.");
        Check.True(!results[0].IsDuplicate && results.Skip(1).All(r => r.IsDuplicate), "Only the first is new.");
        Check.True(results.All(r => r.Id == message.Id), "Every answer carries the id of the first copy.");
        Check.Equal(1, await db.ParsedDepartureBaggages.CountAsync(TestContext.Current.CancellationToken), "One bag row.");
        Check.Equal(1, await db.DepartureBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "One event: a duplicate does not touch the parsed tables.");
        Check.Equal(1, await db.ParsedPassengers.CountAsync(TestContext.Current.CancellationToken), "One passenger row.");
    }

    [Fact(DisplayName = "Duplicate: a duplicate answers with the ack request of the message")]
    public async Task Duplicate_returns_the_ack_request()
    {
        using var db = TestDbContextFactory.Create();
        var raw = BsmText(".V/7LFRA/1/REF1/A", F, N1, P);
        var first = await SendAsync(db, raw);
        var second = await ReceiveAsync(db, raw);
        Check.Equal('A', first.AckRequest, "Ack request of a new message.");
        Check.True(second.IsDuplicate && second.AckRequest == 'A', "A resend is answered with the ack request too.");
    }

    [Fact(DisplayName = "Duplicate: layout differences (CRLF, extra spaces) are still the same message")]
    public async Task Normalised_text_is_the_same_message()
    {
        using var db = TestDbContextFactory.Create();
        await SendAsync(db, "BSM\n.V/7LFRA\n.F/LH400/12NOV/JFK/Y\n.N/0220123456001\n.P/DOE/JOHN\nENDBSM");
        var again = await ReceiveAsync(db, "BSM\r\n.V/7LFRA   \r\n.F/LH400/12NOV/JFK/Y\r\n\r\n.N/0220123456001\r\n.P/DOE/JOHN\r\nENDBSM\r\n");
        Check.True(again.IsDuplicate, "Same text, other layout.");
    }

    [Fact(DisplayName = "Duplicate: the same text from another sender, or with another message type, is not a duplicate")]
    public async Task Scope_is_sender_and_message_type()
    {
        using var db = TestDbContextFactory.Create();
        var raw = BsmText(V, F, N1, P);
        await SendAsync(db, raw, sender: "client-a");
        var otherSender = await ReceiveAsync(db, raw, sender: "client-b");
        Check.True(!otherSender.IsDuplicate, "Other sender.");
        var chg = await ReceiveAsync(db, ChgText(V, F, N1, P), sender: "client-a");
        Check.True(!chg.IsDuplicate, "A BSM CHG is another message type.");
        Check.Equal(3, await db.TextMessages.CountAsync(TestContext.Current.CancellationToken), "Three distinct log rows.");
    }

    [Fact(DisplayName = "Endpoint: a resend is answered 200 with alreadyProcessed = true, ackRequest and the id of the first copy; a new message 202")]
    public async Task Endpoint_answers_resend_with_flag()
    {
        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        var raw = BsmText(".V/7LFRA/1/REF1/A", F, N1, P);

        var first = await client.PostAsJsonAsync("/api/textmessages", new { message = raw }, TestContext.Current.CancellationToken);
        var second = await client.PostAsJsonAsync("/api/textmessages", new { message = raw }, TestContext.Current.CancellationToken);

        Check.Equal(HttpStatusCode.Accepted, first.StatusCode, "First copy.");
        Check.Equal(HttpStatusCode.OK, second.StatusCode, "A duplicate is a success.");
        var firstBody = await first.Content.ReadFromJsonAsync<TextMessageAcceptedResponse>(TestContext.Current.CancellationToken);
        var secondBody = await second.Content.ReadFromJsonAsync<TextMessageAcceptedResponse>(TestContext.Current.CancellationToken);
        Check.True(firstBody is { AlreadyProcessed: false, AckRequest: 'A' }, "New message: not a duplicate, ack echoed.");
        Check.True(secondBody is { AlreadyProcessed: true, AckRequest: 'A' } && secondBody.Id == firstBody!.Id, "Resend: flag, ack and first id.");
        using var scope = factory.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<TextMessageParserDbContext>().TextMessages.SingleAsync(TestContext.Current.CancellationToken);
        Check.Equal(1, stored.DuplicateCount, "One resend counted.");
    }

    private sealed class TextMessageIntakeResultList : List<Application.Services.TextMessageIntakeResult>;
}

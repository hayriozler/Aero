using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Parsers.Messages;
using Aero.TextMessageParser.Application.Parsers.Messages.Bcms;
using Aero.TextMessageParser.Application.Parsers.Messages.Bsms;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aero.TextMessageParser.Api.Tests.Infrastructure;

/// <summary>What the API and the processing service do, without the host: intake, then processing of a stored message.</summary>
internal static class MessagePipeline
{
    public static readonly DateTime T0 = new(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);

    public static async Task<TextMessageIntakeResult> ReceiveAsync(ITextMessageParserDbContext db, string raw,
        DateTime? receivedAtUtc = null, string sender = "client-a", TimeSpan? window = null)
    {
        var (header, footer) = raw.GetMessageIdentifier();
        var message = TextMessage.Create(raw, header, footer, sender, receivedAtUtc);
        var options = new DuplicateDetectionOptions();
        if (window is not null)
            options.Window = window.Value;
        return await new TextMessageIntake(db, Options.Create(options)).StoreAsync(message, TestContext.Current.CancellationToken);
    }

    /// <summary>Receives the text and, unless it is a duplicate, processes it like the background service.</summary>
    public static async Task<TextMessageIntakeResult> SendAsync(ITextMessageParserDbContext db, string raw,
        DateTime? receivedAtUtc = null, string sender = "client-a")
    {
        var stored = await ReceiveAsync(db, raw, receivedAtUtc, sender);
        if (!stored.IsDuplicate)
            Check.True(await ProcessAsync(db, stored.Id), "The message must be processed without errors.");
        return stored;
    }

    public static async Task<bool> ProcessAsync(ITextMessageParserDbContext db, long textMessageId)
    {
        var message = await db.TextMessages.FirstAsync(m => m.Id == textMessageId, TestContext.Current.CancellationToken);
        var ok = await ProcessorFor(message.Header.RoutingKey, db).ProcessAsync(message, TestContext.Current.CancellationToken);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return ok;
    }

    private static IMessageProcessor ProcessorFor(string routingKey, ITextMessageParserDbContext db)
    {
        var map = ElementMapFactory.Create();
        var writer = new ParsedBaggageWriter(db);
        return routingKey switch
        {
            "BSM" => new MessageProcessor<DepartureBagDto>(new BsmParser(map), db, writer),
            "BPM" => new MessageProcessor<DepartureBagDto>(new BpmParser(map), db, writer),
            "BSMCHG" => new MessageProcessor<DepartureBagDto>(new BsmChgParser(map), db, writer),
            "BSMDEL" => new MessageProcessor<BagRemovalDto>(new BsmDelParser(map), db, writer),
            "BUM" => new MessageProcessor<BagRemovalDto>(new BumParser(map), db, writer),
            "BCMFOM" => new MessageProcessor<BcmDto>(new BcmFomParser(map), db, writer),
            "BCMFCM" => new MessageProcessor<BcmDto>(new BcmFcmParser(map), db, writer),
            "BCMDBM" => new MessageProcessor<BcmDto>(new BcmDbmParser(map), db, writer),
            _ => throw new NotSupportedException(routingKey)
        };
    }
}

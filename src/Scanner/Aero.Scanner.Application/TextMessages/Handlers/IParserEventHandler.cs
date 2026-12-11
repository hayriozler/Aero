namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>
/// Applies one kind of event of the Text Message Parser feed to the BRS database. There is one handler per message type and feed (see
/// <see cref="ParserHandlers"/>), so the set of supported and unsupported messages can be read from one place. A handler is idempotent:
/// the feed is at-least-once (an event is acknowledged after it was saved), so the same event can arrive again and must give the
/// same result.
/// </summary>
public interface IParserEventHandler<in TEvent>
{
    /// <summary>The parser message type this handler is for: FOM, FCM, DBM, BSM, BSMCHG, BSMDEL, BUM, BPM or a BCM type on the bag feed.</summary>
    string MessageType { get; }

    /// <summary>Applies the event and saves. Returns what to do with it, see <see cref="ApplyOutcome"/>.</summary>
    Task<ApplyOutcome> HandleAsync(TEvent parserEvent, CancellationToken ct);
}

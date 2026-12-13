namespace Aero.Scanner.Application.TextMessages.Handlers;

/// <summary>A handler that only adds to the tracking history: running its message again changes no bag.</summary>
public interface ITrackingOnlyHandler;

/// <summary>
/// Applies one kind of event of the Text Message Parser to the BRS database. There is one handler per message type and stream (see
/// <see cref="ParserHandlers"/>), so the set of supported and unsupported messages can be read from one place. A handler is idempotent:
/// delivery is at-least-once, so the same event can arrive again and must give the
/// same result.
/// </summary>
public interface IParserEventHandler<in TEvent>
{
    /// <summary>The parser message type this handler is for: FOM, FCM, DBM, BSM, BSMCHG, BSMDEL, BUM, BPM or a BCM type on the bag stream.</summary>
    string MessageType { get; }

    /// <summary>Applies the event and saves. Returns what to do with it, see <see cref="ApplyOutcome"/>.</summary>
    Task<ApplyOutcome> HandleAsync(TEvent parserEvent, CancellationToken ct);
}

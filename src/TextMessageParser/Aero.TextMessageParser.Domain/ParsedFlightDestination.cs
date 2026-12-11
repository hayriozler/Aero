namespace Aero.TextMessageParser.Domain;

/// <summary>
/// One destination (IATA airport code) the .F element of a FOM or FCM named for a <see cref="ParsedFlight"/>. Unique per flight and
/// airport; <see cref="Sequence"/> is the order in which the destinations were first seen, starting at 1.
/// </summary>
public sealed class ParsedFlightDestination
{
    private ParsedFlightDestination() { }

    public long Id { get; private set; }
    public long ParsedFlightId { get; private set; }
    public string Airport { get; private set; } = null!;
    public int Sequence { get; private set; }
    /// <summary>The text message that named this destination first.</summary>
    public long TextMessageId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    internal static ParsedFlightDestination Create(string airport, int sequence, long textMessageId) =>
        new() { Airport = airport, Sequence = sequence, TextMessageId = textMessageId, CreatedAtUtc = DateTime.UtcNow };
}

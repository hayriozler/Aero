namespace Aero.TextMessageParser.Application.Services;

public sealed class DuplicateDetectionOptions
{
    public const string Section = "DuplicateDetection";

    /// <summary>
    /// How long after its last receipt the same text (same sender and message type) still counts as a retransmission. After
    /// that it is a new message and is applied again. Longer than any retransmission or replay after an outage, far shorter than
    /// the year after which a flight message with a day-and-month date repeats word for word. Written as d.hh:mm:ss.
    /// </summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromDays(7);
}

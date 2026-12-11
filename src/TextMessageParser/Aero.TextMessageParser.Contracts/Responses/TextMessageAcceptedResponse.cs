namespace Aero.TextMessageParser.Contracts.Responses;

/// <summary>
/// Answer to POST /api/textmessages. <paramref name="Id"/> is the stored text message. When the same text was received before
/// (same sender and message type) nothing new is stored or parsed: <paramref name="AlreadyProcessed"/> is true and
/// <paramref name="Id"/> is the id of the first copy. <paramref name="AckRequest"/> is the acknowledgement request of the
/// message (.V element), so the sender gets the same answer for a resend.
/// </summary>
public sealed record TextMessageAcceptedResponse(long Id, bool AlreadyProcessed = false, char? AckRequest = null);

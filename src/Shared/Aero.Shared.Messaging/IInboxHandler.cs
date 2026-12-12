using Aero.Shared.Contracts.Messaging;

namespace Aero.Shared.Messaging;

/// <summary>
/// Handles the messages of some types. It is resolved from the same scope as the <see cref="IInboxStore"/> and runs inside
/// the transaction that also records the result, so it must use that scope's DbContext.
/// </summary>
/// <remarks>
/// The handler saves its own changes; they are committed with the result, also when the result is a wait or skipped.
/// When it throws, everything is rolled back and the message is tried again. It can run more than once for a message
/// (a transient database error restarts the whole transaction), so effects outside the database must not be done here.
/// </remarks>
public interface IInboxHandler
{
    /// <summary>A message no handler can handle is dead at once.</summary>
    bool CanHandle(string type, int version);

    Task<InboxResult> HandleAsync(MessageEnvelope message, CancellationToken ct);
}

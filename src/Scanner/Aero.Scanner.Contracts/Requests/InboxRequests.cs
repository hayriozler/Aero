namespace Aero.Scanner.Contracts.Requests;

/// <param name="Ids">The messages to requeue.</param>
/// <param name="Confirm">Needed when one of them changes bags when it runs again, or is a flight update.</param>
public sealed record RequeueInboxMessagesRequest(IReadOnlyList<long> Ids, bool Confirm = false);

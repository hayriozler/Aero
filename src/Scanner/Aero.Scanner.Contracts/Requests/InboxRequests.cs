namespace Aero.Scanner.Contracts.Requests;

public sealed record RequeueInboxMessagesRequest(IReadOnlyList<long> Ids);

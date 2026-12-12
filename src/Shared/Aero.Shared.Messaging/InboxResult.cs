namespace Aero.Shared.Messaging;

/// <summary>What an <see cref="IInboxHandler"/> did with a message: <see cref="Done"/>, <see cref="Skipped"/> or <see cref="Wait"/>.</summary>
public abstract record InboxResult
{
    private InboxResult() { }

    public static InboxResult Done { get; } = new DoneResult();

    /// <summary>There is nothing to do with this message.</summary>
    public static InboxResult Skipped { get; } = new SkippedResult();

    /// <summary>Something the message needs is not there yet.</summary>
    /// <param name="key">What is missing; <see cref="IInboxStore.WakeAsync(string, CancellationToken)"/> with the same key makes the message due again.</param>
    /// <param name="blocksOrderingKey">
    /// True when later messages of the same ordering key must not be handled before this one. False when one of them may be
    /// what this one waits for.
    /// </param>
    /// <param name="expiresAtUtc">From this moment a message that still has to wait is expired instead.</param>
    public static InboxResult Wait(string key, bool blocksOrderingKey, DateTimeOffset? expiresAtUtc = null) =>
        new WaitResult(key, blocksOrderingKey, expiresAtUtc);

    public sealed record DoneResult : InboxResult;

    public sealed record SkippedResult : InboxResult;

    public sealed record WaitResult(string Key, bool BlocksOrderingKey, DateTimeOffset? ExpiresAtUtc) : InboxResult;
}

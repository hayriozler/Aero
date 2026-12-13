namespace Aero.Shared.Messaging;

public sealed class InboxOptions
{
    /// <summary>Failed attempts after which a message is dead.</summary>
    public int MaxAttempts { get; set; } = 8;

    /// <summary>Wait after the first failure; doubled after each further one.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How often a waiting message is tried again without being woken.</summary>
    public TimeSpan WaitRetryDelay { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>The most messages one <see cref="InboxProcessor.ProcessAsync"/> call handles.</summary>
    public int MaxMessagesPerRun { get; set; } = 500;

    /// <summary>How long processed and skipped messages are kept.</summary>
    public TimeSpan ProcessedRetention { get; set; } = TimeSpan.FromDays(30);

    public TimeSpan ExpiredRetention { get; set; } = TimeSpan.FromDays(30);

    public TimeSpan DeadRetention { get; set; } = TimeSpan.FromDays(90);
}

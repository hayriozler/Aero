namespace Aero.TextMessageParser.Application.Publishing;

/// <summary>Section <c>EventPublishing</c>.</summary>
public sealed class EventPublishingOptions
{
    public const string SectionName = "EventPublishing";

    /// <summary>How often the parsed events of a tenant are looked at when there is nothing left to publish.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>The longest wait after repeated failures of a tenant: the wait doubles up to this.</summary>
    public TimeSpan MaxBackoff { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Events read and marked as published together.</summary>
    public int BatchSize { get; set; } = 100;
}

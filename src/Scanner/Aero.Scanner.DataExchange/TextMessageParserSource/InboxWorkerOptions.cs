using Aero.Shared.Messaging;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>
/// How often the inbox is worked on. It shares the section <c>Inbox</c> with <see cref="InboxOptions"/>, which holds the retries and
/// how long handled messages are kept.
/// </summary>
public sealed class InboxWorkerOptions
{
    public const string SectionName = "Inbox";

    /// <summary>Seconds between two looks at the inbox of a tenant when there is nothing left to do.</summary>
    public int PollSeconds { get; set; } = 2;
}

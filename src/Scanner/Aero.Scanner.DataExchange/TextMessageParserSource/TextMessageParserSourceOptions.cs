using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;

namespace Aero.Scanner.DataExchange.TextMessageParserSource;

/// <summary>Settings of the poller that pulls baggage and flight events from the Text Message Parser (section <c>TextMessageParserSource</c>).</summary>
public sealed class TextMessageParserSourceOptions
{
    public const string SectionName = "TextMessageParserSource";

    /// <summary>Set to false to run the Scanner without pulling from the parser.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Seconds between two polls when the parser answers.</summary>
    public int PollSeconds { get; set; } = 10;

    /// <summary>The longest wait, in seconds, after repeated failures (the parser is down): the wait doubles up to this.</summary>
    public int MaxBackoffSeconds { get; set; } = 300;

    /// <summary>Events asked for per request (the parser allows at most 500).</summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>Requests per feed and tenant in one poll, so a large backlog does not keep the other tenants waiting.</summary>
    public int MaxPagesPerPoll { get; set; } = 20;

    /// <summary>
    /// Events are stored in the BRS inbox, acknowledged and applied from there. False applies them directly and drops an event
    /// whose flight or bag is still missing after 24 hours, as before the inbox; kept for one release as the way back.
    /// </summary>
    public bool UseInbox { get; set; } = true;

    /// <summary>A tenant is polled when its catalog entry has both the text parser and the scanner interface.</summary>
    public static bool IsEnabledFor(TenantInfo tenant)
    {
        var interfaces = tenant.TenantInterfaces ?? [];
        return interfaces.Any(i => string.Equals(i.InterfaceCode, TenantInterfaceSettingConst.TextParserInterfaceCodeKey, StringComparison.OrdinalIgnoreCase))
            && interfaces.Any(i => string.Equals(i.InterfaceCode, TenantInterfaceSettingConst.ScannerInterfaceCodeKey, StringComparison.OrdinalIgnoreCase));
    }
}

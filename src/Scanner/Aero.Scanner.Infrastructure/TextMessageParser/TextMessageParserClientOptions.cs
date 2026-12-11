using Aero.Shared.Contracts.Tenancy;

namespace Aero.Scanner.Infrastructure.TextMessageParser;

/// <summary>Settings of the connection to the Text Message Parser API (configuration section <c>TextMessageParser</c>).</summary>
public sealed class TextMessageParserClientOptions
{
    public const string SectionName = "TextMessageParser";

    /// <summary>
    /// Address of the parser API. The default is the Aspire service name, resolved by service discovery; set it to a URL to
    /// reach the parser without Aspire (for example the gateway).
    /// </summary>
    public string BaseUrl { get; set; } = "https+http://textmessageparser-api";

    /// <summary>The client app (a row of the tenant catalog's ClientApps table) the Scanner logs in as.</summary>
    public string ClientId { get; set; } = ClientAppIds.Scanner;

    /// <summary>The secret of <see cref="ClientId"/>. Without it the Scanner does not call the parser.</summary>
    public string? ClientSecret { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ClientSecret);
}

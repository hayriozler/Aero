namespace Aero.Shared.Contracts.Tenancy;

/// <summary>Client application ids used by the services themselves. External systems get their own ids.</summary>
public static class ClientAppIds
{
    public const string Flight = "Aero.Flight.Client";
    public const string Scanner = "Aero.Scanner.Client";
    public const string Fids = "Aero.Fids.Client";
    public const string TextMessageParser = "Aero.TextMessageParser.Client";
}

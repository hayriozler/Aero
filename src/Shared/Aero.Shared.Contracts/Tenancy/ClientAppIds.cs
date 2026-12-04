namespace Aero.Shared.Contracts.Tenancy;

/// <summary>Client application ids used by the services themselves. External systems get their own ids.</summary>
public static class ClientAppIds
{
    public const string Flight = "Aero.Flight";
    public const string Scanner = "Aero.Scanner";
    public const string Fids = "Aero.Fids";
    public const string TextMessageParser = "Aero.TextMessageParser";
}

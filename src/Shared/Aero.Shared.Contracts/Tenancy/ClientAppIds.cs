namespace Aero.Shared.Contracts.Tenancy;

/// <summary>The client applications every tenant gets: one per service that calls another service's API.</summary>
public static class ClientAppIds
{
    public const string Flight = "Aero.Flight";
    public const string Scanner = "Aero.Scanner";
    public const string Fids = "Aero.Fids";
    public const string TextMessageParser = "Aero.TextMessageParser";

    public static IReadOnlyList<string> All { get; } = [Flight, Scanner, Fids, TextMessageParser];
}

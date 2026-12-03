using Aero.Shared.Contracts.Consts;

namespace Aero.Scanner.Contracts.Consts;

public static class SystemDefinedRoles
{
    public const string BaggageAgent = "baggage-agent";
    public const string RamSupervisor = "ramp-supervisor";
    // The Shared admin role name: Shared handlers refuse to delete it.
    public const string Admin = FixedRole.Admin;
}

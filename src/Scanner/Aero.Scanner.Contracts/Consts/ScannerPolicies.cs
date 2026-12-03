namespace Aero.Scanner.Contracts.Consts;

public static class ScannerPolicies
{
    public const string BaggageAgent = nameof(BaggageAgent);
    public const string RamSupervisor = nameof(RamSupervisor);
    public const string AirportOperator = nameof(AirportOperator);
    public const string AirportOrRamp = nameof(AirportOrRamp);
    // Same name as Aero.Shared.Domain.Identity.Audits.Policies.AnyRole, which the Shared audit endpoint requires.
    public const string AnyRole = nameof(AnyRole);
}

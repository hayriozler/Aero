namespace Aero.Scanner.Contracts.Requests;

public sealed record TransferBagRequest(
    string TagNumber,
    string TargetFlightKey,
    string OperatorId);

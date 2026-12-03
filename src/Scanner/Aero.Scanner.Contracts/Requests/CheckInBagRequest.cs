using Aero.Scanner.Contracts.Enums;

namespace Aero.Scanner.Contracts.Requests;

public sealed record CheckInBagRequest(
    string TagNumber,
    string FlightKey,
    decimal WeightKg,
    BaggageClass Class,
    int? PassengerId,
    string OperatorId,
    string DeviceId,
    string LocationCode);

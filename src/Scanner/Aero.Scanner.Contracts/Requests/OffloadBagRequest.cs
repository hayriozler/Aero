using Aero.Scanner.Contracts.Enums;

namespace Aero.Scanner.Contracts.Requests;

public sealed record OffloadBagRequest(
    OffloadReason Reason,
    string OperatorId,
    string DeviceId,
    string LocationCode);

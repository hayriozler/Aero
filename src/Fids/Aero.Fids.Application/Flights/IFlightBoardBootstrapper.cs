using Aero.Fids.Domain.Flights;

namespace Aero.Fids.Application.Flights;

public interface IFlightBoardBootstrapper
{
    Task EnsureBootstrappedAsync(string tenantId, string flightType, CancellationToken ct);

    /// <summary>
    /// Loads the tenant's reference data and both boards from the Flight API again. When a flight load fails the
    /// boards stay as they are and the result says why.
    /// </summary>
    Task<BoardReloadResult> ReloadAsync(string tenantId, CancellationToken ct);
}

/// <summary>
/// One direction of a reload: the flights Flight sent, how many are on the board now, and why loaded ones
/// are not (landed or departed too long ago, not today or tomorrow, no airline code or flight number).
/// </summary>
public sealed record BoardReloadCounts(int RowsReceived, int OnBoard, int Settled, int OutsideWindow, int Incomplete);

/// <summary>
/// The outcome of a reload. With an <see cref="Error"/> the boards were left as they were and there are no counts. <see cref="ErrorCode"/> is
/// the code of the error reply of Flight (or "timeout", "send_failed", "invalid_reply") and <see cref="Reasons"/> its details.
/// <see cref="Previous"/> is what the boards held before, so that screens whose flights are gone can be cleared.
/// </summary>
public sealed record BoardReloadResult(
    bool ReferenceRefreshed, string? Error, DateOnly From = default, DateOnly To = default,
    BoardReloadCounts? Arrivals = null, BoardReloadCounts? Departures = null, IReadOnlyList<FidsFlight>? Previous = null,
    string? ErrorCode = null, IReadOnlyList<string>? Reasons = null);


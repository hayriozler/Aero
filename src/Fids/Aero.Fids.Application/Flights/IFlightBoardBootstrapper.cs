namespace Aero.Fids.Application.Flights;

public interface IFlightBoardBootstrapper
{
    Task EnsureBootstrappedAsync(string tenantId, string flightType, CancellationToken ct);
}

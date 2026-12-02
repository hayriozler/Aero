namespace Aero.Fids.Application.Flights;

public interface IFlightBoardBootstrapper
{
    Task EnsureBootstrappedAsync(string tenantId, string flightType, CancellationToken ct);
}

/// <summary>Creates an HttpClient for the Flight API. Called per request so handler rotation and service discovery keep working in a singleton.</summary>
public interface IFlightApiHttpClients
{
    HttpClient Create();
}

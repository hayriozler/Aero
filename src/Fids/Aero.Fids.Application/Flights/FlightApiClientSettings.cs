namespace Aero.Fids.Application.Flights;

// The secret of the Aero.Fids client app, used to get a client token from the Flight API (configuration
// FlightApi:ClientSecret). The tenant catalog stores only its hash, so it cannot be read from there.
public sealed record FlightApiClientSettings(string? ClientSecret);

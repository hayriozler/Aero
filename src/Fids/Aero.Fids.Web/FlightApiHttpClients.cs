using Aero.Fids.Application.Flights;

namespace Aero.Fids.Web;

internal sealed class FlightApiHttpClients(IHttpClientFactory factory) : IFlightApiHttpClients
{
    public const string ClientName = "flight-api";

    public HttpClient Create() => factory.CreateClient(ClientName);
}

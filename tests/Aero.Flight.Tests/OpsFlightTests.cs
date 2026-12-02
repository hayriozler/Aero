using Aero.Flight.Domain.Ops;

namespace Aero.Flight.Tests;

public class OpsFlightTests
{
    [Fact]
    public void OpsFlight_is_the_abstract_base_of_arrival_and_departure_flights()
    {
        Assert.True(typeof(OpsFlight).IsAbstract);
        Assert.True(typeof(ArrivalFlight).IsSubclassOf(typeof(OpsFlight)));
        Assert.True(typeof(DepartureFlight).IsSubclassOf(typeof(OpsFlight)));
    }
}

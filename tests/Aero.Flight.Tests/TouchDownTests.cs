using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Contracts.Requests.Flights;
using static Aero.Flight.Tests.FlightServices;

namespace Aero.Flight.Tests;

public class TouchDownTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_save_without_a_touchdown_time_keeps_the_stored_one()
    {
        await using var context = await ContextAsync(nameof(A_save_without_a_touchdown_time_keeps_the_stored_one));
        var (_, flight) = await Creation(context).CreateArrivalAsync(new ArrivalFlightCreationInput("TK", "100", _noon, "LHR"), Ct);
        flight!.RecordTouchDown(_noon);
        await context.SaveChangesAsync(Ct);

        await Update(context).ReplaceArrivalAsync(flight.Id, new UpdateArrivalFlightRequest(_noon, "LHR", "J", "100", "SKD"), Ct);
        Assert.Equal(_noon, flight.TouchDown);

        await Update(context).ReplaceArrivalAsync(flight.Id, new UpdateArrivalFlightRequest(_noon, "LHR", "J", "100", "SKD", TouchDown: _noon.AddMinutes(3)), Ct);
        Assert.Equal(_noon.AddMinutes(3), flight.TouchDown);
    }
}

using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Tests;

public class BulkResourcePayerTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Every_allocation_of_the_type_on_the_flight_gets_the_payer_and_nothing_else_changes()
    {
        var options = new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(nameof(Every_allocation_of_the_type_on_the_flight_gets_the_payer_and_nothing_else_changes))
            .Options;
        var ct = TestContext.Current.CancellationToken;
        long flightId, otherFlightId;
        await using (var seed = new AeroFlightDbContext(options))
        {
            var flight = DepartureFlight.Create("TK", "TK300", _noon, "LHR", "D");
            var other = DepartureFlight.Create("TK", "TK301", _noon, "LHR", "D");
            seed.AddRange(flight, other);
            await seed.SaveChangesAsync(ct);

            flight.AddCounter("101").UpdateStatus("OPN");
            flight.AddCounter("102").UpdatePayer("OLD");
            flight.AddGate("A1");
            other.AddCounter("201");
            await seed.SaveChangesAsync(ct);
            (flightId, otherFlightId) = (flight.Id, other.Id);
        }

        await using var context = new AeroFlightDbContext(options);
        var result = await new BulkUpdateResourcePayerCommandHandler<OpsCounter>(context)
            .HandleAsync(new BulkUpdateResourcePayerCommand<OpsCounter>(flightId, "ACME"), ct);

        Assert.Equal(["ACME", "ACME"], result.Select(r => r.PayerCompanyCode));

        await using var verify = new AeroFlightDbContext(options);
        var counters = await verify.Set<OpsCounter>().OrderBy(c => c.Code).ToListAsync(ct);
        Assert.Equal(["ACME", "ACME", null], counters.Select(c => c.PayerCompanyCode));
        Assert.Equal("OPN", counters[0].StatusCode);
        Assert.Equal(otherFlightId, counters[2].FlightId);
        Assert.Null((await verify.Set<OpsDepartureGate>().SingleAsync(ct)).PayerCompanyCode);
    }

    [Theory]
    [InlineData("ACME", true)]
    [InlineData("ABCDEFGHIJ", true)]
    [InlineData("ABCDEFGHIJK", false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    public void A_payer_code_is_required_and_at_most_ten_characters(string payer, bool valid)
    {
        var result = new BulkResourcePayerRequestValidator().Validate(new BulkResourcePayerRequest(payer));

        Assert.Equal(valid, result.IsValid);
    }
}

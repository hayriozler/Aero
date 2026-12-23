using Aero.Flight.Application.OpsFlights;
using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.OpsFlights.Handlers;
using Aero.Flight.Application.Resources;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Aero.Flight.Tests.FlightServices;

namespace Aero.Flight.Tests;

public class BilledFlightTests
{
    private static readonly DateTimeOffset _noon = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<Type> ChildTypes() => [.. BilledFlightGuard.Children.Keys];

    private static async Task<(AeroFlightDbContext Context, ArrivalFlight Arrival, DepartureFlight Departure)> FlightsAsync(string name)
    {
        var context = await ContextAsync(name);
        var (_, arrival) = await Creation(context).CreateArrivalAsync(new ArrivalFlightCreationInput("TK", "100", _noon, "LHR"), Ct);
        var (_, departure) = await Creation(context).CreateDepartureAsync(new DepartureFlightCreationInput("TK", "101", _noon.AddHours(2), "LHR"), Ct);
        return (context, arrival!, departure!);
    }

    // The same save an operator makes to bill a flight.
    private static async Task BillAsync(AeroFlightDbContext context, OpsFlight flight)
    {
        flight.FlightUpdateStatus(FlightStatusCodes.Invoiced);
        await context.SaveChangesAsync(Ct);
    }

    private static async Task AssertRefusedAsync(AeroFlightDbContext context, Func<Task> change)
    {
        await Assert.ThrowsAsync<BilledFlightException>(change);
        context.ChangeTracker.Clear();
    }

    [Fact]
    public async Task A_billed_arrival_refuses_edits_status_changes_and_deletion()
    {
        var (context, arrival, _) = await FlightsAsync(nameof(A_billed_arrival_refuses_edits_status_changes_and_deletion));
        await using var _c = context;
        await BillAsync(context, arrival);

        await AssertRefusedAsync(context, () => Update(context).ReplaceArrivalAsync(
            arrival.Id, new UpdateArrivalFlightRequest(_noon.AddHours(1), "LHR", "J", "100", "INV"), Ct));
        await AssertRefusedAsync(context, () => Update(context).ReplaceArrivalAsync(
            arrival.Id, new UpdateArrivalFlightRequest(_noon, "LHR", "J", "100", "SKD"), Ct));
        await AssertRefusedAsync(context, () => new DeleteArrivalFlightCommandHandler(context, Rules)
            .HandleAsync(new DeleteArrivalFlightCommand(arrival.Id), Ct));

        var stored = await context.Set<ArrivalFlight>().AsNoTracking().SingleAsync(Ct);
        Assert.Equal((FlightStatusCodes.Invoiced, _noon), (stored.Status, stored.Sta));
    }

    [Fact]
    public async Task A_billed_departure_refuses_status_changes_and_deletion()
    {
        var (context, _, departure) = await FlightsAsync(nameof(A_billed_departure_refuses_status_changes_and_deletion));
        await using var _c = context;
        await BillAsync(context, departure);

        await AssertRefusedAsync(context, () => Status<DepartureFlight>(context, departure.Id, FlightStatusCodes.Cancelled));
        await AssertRefusedAsync(context, () => new DeleteDepartureFlightCommandHandler(context, Rules)
            .HandleAsync(new DeleteDepartureFlightCommand(departure.Id), Ct));

        Assert.Equal(FlightStatusCodes.Invoiced, (await context.Set<DepartureFlight>().AsNoTracking().SingleAsync(Ct)).Status);
    }

    [Theory]
    [MemberData(nameof(ChildTypes))]
    public async Task A_billed_flight_refuses_new_child_rows(Type child)
    {
        var (context, arrival, departure) = await FlightsAsync($"{nameof(A_billed_flight_refuses_new_child_rows)}-{child.Name}");
        await using var _c = context;
        await BillAsync(context, arrival);
        await BillAsync(context, departure);

        var (arrivalProperty, departureProperty) = BilledFlightGuard.Children[child];
        foreach (var (property, id) in new[] { (arrivalProperty, arrival.Id), (departureProperty, departure.Id) })
        {
            if (property is null)
                continue;
            var row = Activator.CreateInstance(child, nonPublic: true)!;
            context.Entry(row).Property(property).CurrentValue = id;
            context.Add(row);
            await AssertRefusedAsync(context, () => context.SaveChangesAsync(Ct));
        }
    }

    [Fact]
    public void Every_flight_child_in_the_model_is_guarded()
    {
        using var context = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>()
            .UseInMemoryDatabase(nameof(Every_flight_child_in_the_model_is_guarded)).Options);
        string[] links = ["FlightId", "ArrivalFlightId", "DepartureFlightId"];
        var children = context.Model.GetEntityTypes()
            .Where(t => !t.IsOwned() && !t.ClrType.IsAbstract && !t.ClrType.IsSubclassOf(typeof(OpsFlight))
                && t.ClrType.Namespace!.StartsWith("Aero.Flight.Domain.Ops", StringComparison.Ordinal)
                && t.GetProperties().Any(p => links.Contains(p.Name)))
            .Select(t => t.ClrType);

        Assert.Empty(children.Except(BilledFlightGuard.Children.Keys));
    }

    [Fact]
    public async Task A_billed_flight_is_not_linked_or_offered_for_a_resource()
    {
        var (context, arrival, departure) = await FlightsAsync(nameof(A_billed_flight_is_not_linked_or_offered_for_a_resource));
        await using var _c = context;
        arrival.UpdateAircraft("TCABC", null, null, null);
        departure.UpdateAircraft("TCABC", null, null, null);
        await BillAsync(context, departure);

        await new FlightAutoLinker(context).TryLinkArrivalAsync(arrival, Ct);
        Assert.Null(arrival.DepartureFlightId);
        await AssertRefusedAsync(context, () => new LinkFlightsCommandHandler(context)
            .HandleAsync(new LinkFlightsCommand(arrival.Id, departure.Id), Ct));

        var day = DateOnly.FromDateTime(_noon.UtcDateTime);
        var offered = await new GetUnassignedFlightsQueryHandler(context)
            .HandleAsync(new GetUnassignedFlightsQuery("gate", day.AddDays(-1), day.AddDays(1)), Ct);
        Assert.Equal("Arrival", Assert.Single(offered).Direction);
    }

    private static Task<bool> Status<TFlight>(AeroFlightDbContext context, long id, string status) where TFlight : OpsFlight =>
        new UpdateFlightStatusCommandHandler<TFlight>(context, Rules, AutoClose).HandleAsync(new UpdateFlightStatusCommand<TFlight>(id, status), Ct);
}

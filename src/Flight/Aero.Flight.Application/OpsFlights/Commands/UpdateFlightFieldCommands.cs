using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;
using Aero.Shared.Application;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.OpsFlights.Commands;


public sealed record UpdateFlightStatusCommand<TFlight>(long Id, string StatusCode) where TFlight : OpsFlight;
public sealed record UpdateFlightTerminalCommand<TFlight>(long Id, string? TerminalCode) where TFlight : OpsFlight;
public sealed record UpdateFlightRegistrationCommand<TFlight>(long Id, string? AircraftCode) where TFlight : OpsFlight;

public sealed class UpdateFlightStatusCommandHandler<TFlight>(IFlightDbContext db, IRuleEngine ruleEngine, IResourceAutoCloseService resourceAutoClose)
    : ICommandHandler<UpdateFlightStatusCommand<TFlight>, bool>
    where TFlight : OpsFlight
{
    public async Task<bool> HandleAsync(UpdateFlightStatusCommand<TFlight> command, CancellationToken ct)
    {
        var flight = await db.Query<TFlight>().FirstOrDefaultAsync(f => f.Id == command.Id, ct);
        if (flight is null)
            return false;

        UpdateFlightSteps.ApplyStatus(flight, command.StatusCode);

        await ruleEngine.EvaluateAsync(flight is ArrivalFlight ? RuleTrigger.ArrivalUpdated : RuleTrigger.DepartureUpdated, flight, ct);
        await ruleEngine.EvaluateAsync(RuleTrigger.FlightUpdated, flight, ct);
        if (flight is ArrivalFlight arrival)
            await resourceAutoClose.CloseAllIfCompletedAsync(arrival, ct);
        else if (flight is DepartureFlight departure)
            await resourceAutoClose.CloseAllIfCompletedAsync(departure, ct);
        await db.SaveChangesAsync(ct);
        return true;
    }
}

public sealed class UpdateFlightTerminalCommandHandler<TFlight>(IFlightDbContext db, IRuleEngine ruleEngine)
    : ICommandHandler<UpdateFlightTerminalCommand<TFlight>, bool>
    where TFlight : OpsFlight
{
    public async Task<bool> HandleAsync(UpdateFlightTerminalCommand<TFlight> command, CancellationToken ct)
    {
        var flight = await db.Query<TFlight>().FirstOrDefaultAsync(f => f.Id == command.Id, ct);
        if (flight is null)
            return false;

        flight.UpdateTerminal(command.TerminalCode);

        await ruleEngine.EvaluateAsync(flight is ArrivalFlight ? RuleTrigger.ArrivalUpdated : RuleTrigger.DepartureUpdated, flight, ct);
        await ruleEngine.EvaluateAsync(RuleTrigger.FlightUpdated, flight, ct);
        await db.SaveChangesAsync(ct);
        return true;
    }
}

public sealed class UpdateFlightRegistrationCommandHandler<TFlight>(IFlightDbContext db, IRuleEngine ruleEngine, IFlightAutoLinker autoLinker)
    : ICommandHandler<UpdateFlightRegistrationCommand<TFlight>, bool>
    where TFlight : OpsFlight
{
    public async Task<bool> HandleAsync(UpdateFlightRegistrationCommand<TFlight> command, CancellationToken ct)
    {
        var flight = await db.Query<TFlight>().FirstOrDefaultAsync(f => f.Id == command.Id, ct);
        if (flight is null)
            return false;

        flight.UpdateAircraft(command.AircraftCode, flight.AircraftTypeCode, flight.OperatingAirlineCode, flight.AircraftOwner);

        await ruleEngine.EvaluateAsync(flight is ArrivalFlight ? RuleTrigger.ArrivalUpdated : RuleTrigger.DepartureUpdated, flight, ct);
        await ruleEngine.EvaluateAsync(RuleTrigger.FlightUpdated, flight, ct);
        await db.SaveChangesAsync(ct);

        // A registration change may newly match an unlinked flight on the other side.
        if (flight is ArrivalFlight arrival)
            await autoLinker.TryLinkArrivalAsync(arrival, ct);
        else if (flight is DepartureFlight departure)
            await autoLinker.TryLinkDepartureAsync(departure, ct);

        return true;
    }
}

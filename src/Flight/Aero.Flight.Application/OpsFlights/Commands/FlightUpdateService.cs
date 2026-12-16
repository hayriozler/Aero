using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.InboundProcessors;
using Aero.Flight.Application.OpsFlights.Queries;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Contracts.Inbound;
using Aero.Flight.Contracts.Requests.Flights;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.OpsFlights.Commands;

// Single place every flight-update source funnels through — Replace (full) and Patch (sparse) share the same rules/save/auto-link tail.
public interface IFlightUpdateService
{
    Task<UpdateFlightResult> ReplaceArrivalAsync(long id, UpdateArrivalFlightRequest request, CancellationToken ct);
    Task<UpdateFlightResult> ReplaceDepartureAsync(long id, UpdateDepartureFlightRequest request, CancellationToken ct);
    Task PatchArrivalAsync(ArrivalFlight flight, ArrivalFlightUpdated message, CancellationToken ct);
    Task PatchDepartureAsync(DepartureFlight flight, DepartureFlightUpdated message, CancellationToken ct);
}

public sealed class FlightUpdateService(
    IFlightDbContext db, IRuleEngine ruleEngine, IFlightCountryTypeResolver countryTypeResolver, IFlightAutoLinker autoLinker,
    IResourceAutoCloseService resourceAutoClose)
    : IFlightUpdateService
{
    public async Task<UpdateFlightResult> ReplaceArrivalAsync(long id, UpdateArrivalFlightRequest request, CancellationToken ct)
    {
        var flight = await db.Query<ArrivalFlight>().FirstOrDefaultAsync(f => f.Id == id, ct);
        if (flight is null)
            return new UpdateFlightResult(UpdateFlightOutcome.NotFound, null);

        var r = request with { FlightNumber = FlightNumberFormat.Normalize(request.FlightNumber) };
        var day = await FlightDay.LoadAsync(db, ct);
        var rescheduled = flight.Sta != r.Sta;
        var flightDate = rescheduled ? day.Of(r.Sta) : flight.FlightDate;
        var identityChanged = flightDate != flight.FlightDate || FlightDay.NumberKey(flight.FlightNumber) != FlightDay.NumberKey(r.FlightNumber);
        Task<bool> IsTaken() => FlightDay.IsTakenAsync<ArrivalFlight>(db, r.FlightNumber, flightDate, id, ct);
        if (identityChanged && await IsTaken())
            return new UpdateFlightResult(UpdateFlightOutcome.DuplicateFlight, null);

        if (r.AirlineCode is { } airline && !await UpdateFlightSteps.TryApplyAirlineAsync(db, flight, airline, ct))
            return new UpdateFlightResult(UpdateFlightOutcome.UnknownAirline, null);

        UpdateFlightSteps.ApplyFlightNumber(flight, r.FlightNumber);
        UpdateFlightSteps.ApplyStatus(flight, r.StatusCode);
        if (rescheduled)
        {
            flight.UpdateSta(r.Sta);
            flight.SetFlightDate(flightDate);
        }
        flight.UpdateOrigin(r.OriginAirportCode, r.DivertAirportCode, r.PreviousAirportCode);

        var previousAircraftCode = flight.AircraftCode;
        UpdateFlightSteps.ApplyCommonFields(flight,
            new CommonFlightUpdateFields(r.CallSign, r.CodeshareNumber, r.FlightTypeCode, r.AircraftCode, r.AircraftTypeCode,
                r.OperatingAirlineCode, r.TerminalCode, r.ParkPositionCode, r.HandlingAgentCode, r.Comment,
                r.PaxTotal, r.PaxTransit, r.PaxAssistanceRequired, r.Pax1, r.Pax2, r.Pax3, r.CrewNumber, r.CrewCockpit,
                r.BaggageWeight, r.BaggageTotal, r.CargoWeight, r.MailWeight, r.TotalWeight, r.EquipmentWeight, r.CabinLuggage));
        flight.UpdateEta(r.Eta);
        if (r.TouchDown is { } touchDown) flight.RecordTouchDown(touchDown);
        if (r.Ata is { } ata) flight.RecordAta(ata);
        if (r.OnBlock is { } onBlock) flight.RecordOnBlock(onBlock);

        if (!await FinalizeArrivalAsync(flight, previousAircraftCode, IsTaken, ct))
            return new UpdateFlightResult(UpdateFlightOutcome.DuplicateFlight, null);

        return new UpdateFlightResult(UpdateFlightOutcome.Updated, FlightResponseFactory.FromArrival(flight));
    }

    public async Task<UpdateFlightResult> ReplaceDepartureAsync(long id, UpdateDepartureFlightRequest request, CancellationToken ct)
    {
        var flight = await db.Query<DepartureFlight>().FirstOrDefaultAsync(f => f.Id == id, ct);
        if (flight is null)
            return new UpdateFlightResult(UpdateFlightOutcome.NotFound, null);

        var r = request with { FlightNumber = FlightNumberFormat.Normalize(request.FlightNumber) };
        var day = await FlightDay.LoadAsync(db, ct);
        var rescheduled = flight.Std != r.Std;
        var flightDate = rescheduled ? day.Of(r.Std) : flight.FlightDate;
        var identityChanged = flightDate != flight.FlightDate || FlightDay.NumberKey(flight.FlightNumber) != FlightDay.NumberKey(r.FlightNumber);
        Task<bool> IsTaken() => FlightDay.IsTakenAsync<DepartureFlight>(db, r.FlightNumber, flightDate, id, ct);
        if (identityChanged && await IsTaken())
            return new UpdateFlightResult(UpdateFlightOutcome.DuplicateFlight, null);

        if (r.AirlineCode is { } airline && !await UpdateFlightSteps.TryApplyAirlineAsync(db, flight, airline, ct))
            return new UpdateFlightResult(UpdateFlightOutcome.UnknownAirline, null);

        UpdateFlightSteps.ApplyFlightNumber(flight, r.FlightNumber);
        UpdateFlightSteps.ApplyStatus(flight, r.StatusCode);
        if (rescheduled)
        {
            flight.UpdateStd(r.Std);
            flight.SetFlightDate(flightDate);
        }
        flight.UpdateDestination(r.DestinationAirportCode, r.NextAirportCode);

        var previousAircraftCode = flight.AircraftCode;
        UpdateFlightSteps.ApplyCommonFields(flight,
            new CommonFlightUpdateFields(r.CallSign, r.CodeshareNumber, r.FlightTypeCode, r.AircraftCode, r.AircraftTypeCode,
                r.OperatingAirlineCode, r.TerminalCode, r.ParkPositionCode, r.HandlingAgentCode, r.Comment,
                r.PaxTotal, r.PaxTransit, r.PaxAssistanceRequired, r.Pax1, r.Pax2, r.Pax3, r.CrewNumber, r.CrewCockpit,
                r.BaggageWeight, r.BaggageTotal, r.CargoWeight, r.MailWeight, r.TotalWeight, r.EquipmentWeight, r.CabinLuggage));
        flight.UpdateEtd(r.Etd);
        if (r.Atd is { } atd) flight.RecordAtd(atd);
        if (r.OffBlock is { } offBlock) flight.RecordOffBlock(offBlock);
        if (r.TakeOff is { } takeOff) flight.RecordTakeOff(takeOff);

        if (!await FinalizeDepartureAsync(flight, previousAircraftCode, IsTaken, ct))
            return new UpdateFlightResult(UpdateFlightOutcome.DuplicateFlight, null);

        return new UpdateFlightResult(UpdateFlightOutcome.Updated, FlightResponseFactory.FromDeparture(flight));
    }

    public async Task PatchArrivalAsync(ArrivalFlight flight, ArrivalFlightUpdated message, CancellationToken ct)
    {
        var previousAircraftCode = flight.AircraftCode;
        flight.ApplyUpdate(message);
        // A patch changes neither the number nor the scheduled time.
        await FinalizeArrivalAsync(flight, previousAircraftCode, () => Task.FromResult(false), ct);
    }

    public async Task PatchDepartureAsync(DepartureFlight flight, DepartureFlightUpdated message, CancellationToken ct)
    {
        var previousAircraftCode = flight.AircraftCode;
        flight.ApplyUpdate(message);
        // A patch changes neither the number nor the scheduled time.
        await FinalizeDepartureAsync(flight, previousAircraftCode, () => Task.FromResult(false), ct);
    }

    // Replace and patch both end here, so the country type follows the route however it changed.
    private async Task<bool> FinalizeArrivalAsync(ArrivalFlight flight, string? previousAircraftCode, Func<Task<bool>> isTaken, CancellationToken ct)
    {
        flight.UpdateCountryType(await countryTypeResolver.ResolveAsync([flight.OriginAirportCode, flight.PreviousAirportCode], ct));
        await ruleEngine.EvaluateAsync(RuleTrigger.ArrivalUpdated, flight, ct);
        await ruleEngine.EvaluateAsync(RuleTrigger.FlightUpdated, flight, ct);
        await resourceAutoClose.CloseAllIfCompletedAsync(flight, ct);
        if (!await FlightDay.TrySaveAsync(db, isTaken, ct))
            return false;
        await UpdateFlightSteps.RelinkIfAircraftChangedAsync(previousAircraftCode, flight.AircraftCode, c => autoLinker.TryLinkArrivalAsync(flight, c), ct);
        return true;
    }

    private async Task<bool> FinalizeDepartureAsync(DepartureFlight flight, string? previousAircraftCode, Func<Task<bool>> isTaken, CancellationToken ct)
    {
        flight.UpdateCountryType(await countryTypeResolver.ResolveAsync([flight.DestinationAirportCode, flight.NextAirportCode], ct));
        await ruleEngine.EvaluateAsync(RuleTrigger.DepartureUpdated, flight, ct);
        await ruleEngine.EvaluateAsync(RuleTrigger.FlightUpdated, flight, ct);
        await resourceAutoClose.CloseAllIfCompletedAsync(flight, ct);
        if (!await FlightDay.TrySaveAsync(db, isTaken, ct))
            return false;

        await UpdateFlightSteps.RelinkIfAircraftChangedAsync(previousAircraftCode, flight.AircraftCode,
            c => autoLinker.TryLinkDepartureAsync(flight, c), ct);
        return true;
    }
}

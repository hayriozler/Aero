using Aero.Flight.Application.Interfaces;
using Aero.Flight.Application.OpsFlights.Resources;
using Aero.Flight.Application.Rules;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;

namespace Aero.Flight.Application.OpsFlights.Commands;

public sealed record ArrivalFlightCreationInput(
    string AirlineCode, string FlightNumber, DateTimeOffset Sta, string OriginAirportCode,
    string? PreviousAirportCode = null,
    string? FlightTypeCode = null, string? StatusCode = null,
    string? CallSign = null, int? CodeshareNumber = null,
    IReadOnlyList<(string AirlineCode, string FlightNumber)>? Codeshares = null,
    string? AircraftCode = null, string? AircraftTypeCode = null, string? OperatingAirlineCode = null,
    string? TerminalCode = null, string? HandlingAgentCode = null, string? Comment = null,
    int? PaxTotal = null, string? DefaultGateCode = null);

public sealed record DepartureFlightCreationInput(
    string AirlineCode, string FlightNumber, DateTimeOffset Std, string DestinationAirportCode,
    string? NextAirportCode = null,
    string? FlightTypeCode = null, string? StatusCode = null,
    string? CallSign = null, int? CodeshareNumber = null,
    IReadOnlyList<(string AirlineCode, string FlightNumber)>? Codeshares = null,
    string? AircraftCode = null, string? AircraftTypeCode = null, string? OperatingAirlineCode = null,
    string? TerminalCode = null, string? HandlingAgentCode = null, string? Comment = null,
    int? PaxTotal = null, string? DefaultGateCode = null);

public interface IFlightCreationService
{
    Task<(CreateFlightOutcome Outcome, ArrivalFlight? Flight)> CreateArrivalAsync(ArrivalFlightCreationInput input, CancellationToken ct);
    Task<(CreateFlightOutcome Outcome, DepartureFlight? Flight)> CreateDepartureAsync(DepartureFlightCreationInput input, CancellationToken ct);
}

public sealed class FlightCreationService(
    IFlightDbContext db, IRuleEngine ruleEngine, IFlightCountryTypeResolver countryTypeResolver,
    IFlightAutoLinker autoLinker, IResourceDefaultStatusResolver statusResolver)
    : IFlightCreationService
{
    public async Task<(CreateFlightOutcome Outcome, ArrivalFlight? Flight)> CreateArrivalAsync(ArrivalFlightCreationInput input, CancellationToken ct)
    {
        var flightNumber = FlightNumberFormat.Normalize(input.FlightNumber);
        var day = await FlightDay.LoadAsync(db, ct);
        var flightDate = day.Of(input.Sta);
        Task<bool> IsTaken() => FlightDay.IsTakenAsync<ArrivalFlight>(db, flightNumber, flightDate, 0, ct);
        if (await IsTaken())
            return (CreateFlightOutcome.DuplicateFlight, null);

        var (origin, previous) = RouteAirports.Fill(input.OriginAirportCode, input.PreviousAirportCode, "origin", "previous airport");
        var countryType = await countryTypeResolver.ResolveAsync([origin, previous], ct);
        var flight = ArrivalFlight.Create(input.AirlineCode, flightNumber, input.Sta, origin, countryType, previous);
        flight.SetFlightDate(flightDate);

        if (input.FlightTypeCode is { } flightTypeCode) flight.UpdateFlightTypeCode(flightTypeCode);
        if (input.StatusCode is { } statusCode) flight.FlightUpdateStatus(statusCode);
        flight.UpdateCallSign(input.CallSign);
        flight.UpdateCodeshareNumber(input.CodeshareNumber);
        foreach (var cs in input.Codeshares ?? []) flight.AddCodeShare(cs.AirlineCode, cs.FlightNumber);
        flight.UpdateAircraft(input.AircraftCode, input.AircraftTypeCode, input.OperatingAirlineCode, null);
        flight.UpdateTerminal(input.TerminalCode);
        flight.UpdateHandling(input.HandlingAgentCode);
        flight.UpdateComment(input.Comment);
        flight.UpdatePaxCounts(input.PaxTotal, null, null, null, null, null, null, null);

        if (!string.IsNullOrWhiteSpace(input.DefaultGateCode))
            await statusResolver.EnsureDefaultStatusAsync(flight.AddGate(input.DefaultGateCode), ct);

        await ruleEngine.EvaluateAsync(RuleTrigger.ArrivalCreated, flight, ct);
        await ruleEngine.EvaluateAsync(RuleTrigger.FlightCreated, flight, ct);

        db.Add(flight);
        if (!await FlightDay.TrySaveAsync(db, IsTaken, ct))
            return (CreateFlightOutcome.DuplicateFlight, null);

        await autoLinker.TryLinkArrivalAsync(flight, ct);

        return (CreateFlightOutcome.Created, flight);
    }

    public async Task<(CreateFlightOutcome Outcome, DepartureFlight? Flight)> CreateDepartureAsync(DepartureFlightCreationInput input, CancellationToken ct)
    {
        var flightNumber = FlightNumberFormat.Normalize(input.FlightNumber);
        var day = await FlightDay.LoadAsync(db, ct);
        var flightDate = day.Of(input.Std);
        Task<bool> IsTaken() => FlightDay.IsTakenAsync<DepartureFlight>(db, flightNumber, flightDate, 0, ct);
        if (await IsTaken())
            return (CreateFlightOutcome.DuplicateFlight, null);

        var (destination, next) = RouteAirports.Fill(input.DestinationAirportCode, input.NextAirportCode, "final destination", "next airport");
        var countryType = await countryTypeResolver.ResolveAsync([destination, next], ct);
        var flight = DepartureFlight.Create(input.AirlineCode, flightNumber, input.Std, destination, countryType, next);
        flight.SetFlightDate(flightDate);

        if (input.FlightTypeCode is { } flightTypeCode) flight.UpdateFlightTypeCode(flightTypeCode);
        if (input.StatusCode is { } statusCode) flight.FlightUpdateStatus(statusCode);
        flight.UpdateCallSign(input.CallSign);
        flight.UpdateCodeshareNumber(input.CodeshareNumber);
        foreach (var cs in input.Codeshares ?? []) flight.AddCodeShare(cs.AirlineCode, cs.FlightNumber);
        flight.UpdateAircraft(input.AircraftCode, input.AircraftTypeCode, input.OperatingAirlineCode, null);
        flight.UpdateTerminal(input.TerminalCode);
        flight.UpdateHandling(input.HandlingAgentCode);
        flight.UpdateComment(input.Comment);
        flight.UpdatePaxCounts(input.PaxTotal, null, null, null, null, null, null, null);

        if (!string.IsNullOrWhiteSpace(input.DefaultGateCode))
            await statusResolver.EnsureDefaultStatusAsync(flight.AddGate(input.DefaultGateCode), ct);

        await ruleEngine.EvaluateAsync(RuleTrigger.DepartureCreated, flight, ct);
        await ruleEngine.EvaluateAsync(RuleTrigger.FlightCreated, flight, ct);

        db.Add(flight);
        if (!await FlightDay.TrySaveAsync(db, IsTaken, ct))
            return (CreateFlightOutcome.DuplicateFlight, null);

        await autoLinker.TryLinkDepartureAsync(flight, ct);

        return (CreateFlightOutcome.Created, flight);
    }
}

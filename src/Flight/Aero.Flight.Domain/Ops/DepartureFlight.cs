using Aero.Flight.Domain.Ops.Delays;
using Aero.Flight.Domain.Ops.Passengers;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Domain.Ops.Services;

namespace Aero.Flight.Domain.Ops;

public sealed class DepartureFlight : OpsFlight
{
    private readonly List<OpsDeparturePassenger> _passengers = [];
    private readonly List<OpsDepartureBelt> _opsBelts = [];
    private readonly List<OpsDepartureGate> _opsGates = [];
    private readonly List<OpsCounter> _opsCounters = [];
    private readonly List<OpsDepartureService> _services = [];
    private readonly List<OpsDepartureCodeShare> _codeShares = [];
    private readonly List<OpsDepartureDelay> _delays = [];
    private readonly List<OpsFlightParkPosition> _parkPositions = [];

    public long? ArrivalFlightId { get; private set; }
    public DateTimeOffset Std { get; private set; }
    public DateTimeOffset? Etd { get; private set; }
    public DateTimeOffset? Atd { get; private set; }
    public DateTimeOffset? OffBlock { get; private set; }
    public DateTimeOffset? TakeOff { get; private set; }


    // The final destination.
    public string DestinationAirportCode { get; private set; } = string.Empty;
    // The next stop after this airport; the destination itself for a direct flight.
    public string NextAirportCode { get; private set; } = string.Empty;

    // Derived from the actual OpsDepartureGate/OpsDepartureBelt/OpsCounter rows — not stored — so
    // there's no way for these to drift from what's really assigned. See ResourceRollup.
    public string? Gates => ResourceRollup.Codes(_opsGates);
    public string? GateStatusCode => ResourceRollup.StatusCode(_opsGates);
    public DateTimeOffset? GateBegin => ResourceRollup.Begin(_opsGates);
    public DateTimeOffset? FinalCall { get; private set; }
    public DateTimeOffset? GateEnd => ResourceRollup.End(_opsGates);
    public string? Counters => ResourceRollup.Codes(_opsCounters);
    public string? CounterStatusCode => ResourceRollup.StatusCode(_opsCounters);
    public DateTimeOffset? CounterBegin => ResourceRollup.Begin(_opsCounters);
    public DateTimeOffset? CounterEnd => ResourceRollup.End(_opsCounters);
    public string? Belts => ResourceRollup.Codes(_opsBelts);
    public string? BeltStatusCode => ResourceRollup.StatusCode(_opsBelts);
    public DateTimeOffset? BeltBegin => ResourceRollup.Begin(_opsBelts);
    public DateTimeOffset? BeltEnd => ResourceRollup.End(_opsBelts);

    public DateTimeOffset FlightDateTime => Etd ?? Std;

    public IReadOnlyCollection<OpsDeparturePassenger> Passengers => _passengers;
    public IReadOnlyCollection<OpsDepartureBelt> OpsBelts => _opsBelts;
    public IReadOnlyCollection<OpsDepartureGate> OpsGates => _opsGates;
    public IReadOnlyCollection<OpsCounter> OpsCounters => _opsCounters;
    public IReadOnlyCollection<OpsDepartureService> Services => _services;
    public IReadOnlyCollection<OpsDepartureCodeShare> CodeShares => _codeShares;
    public IReadOnlyCollection<OpsDepartureDelay> Delays => _delays;
    public IReadOnlyCollection<OpsFlightParkPosition> ParkPositions => _parkPositions;
    private DepartureFlight() { }

    private DepartureFlight(string airlineCode, string flightNumber, DateTimeOffset std, string destinationAirportCode, string countryType, string? nextAirportCode)
        : base(airlineCode, flightNumber, countryType)
    {
        Std = std;
        UpdateFlightDate(std.Date);
        DestinationAirportCode = destinationAirportCode;
        NextAirportCode = string.IsNullOrWhiteSpace(nextAirportCode) ? destinationAirportCode : nextAirportCode;
    }

    public static DepartureFlight Create(string airlineCode, string flightNumber, DateTimeOffset std, string destinationAirportCode,
        string countryType, string? nextAirportCode = null)
        => new(airlineCode, flightNumber, std, destinationAirportCode, countryType, nextAirportCode);

    public void UpdateStd(DateTimeOffset std)
    {
        if (Std == std) return;
        Std = std;
        UpdateFlightDate(std);
    }
    public void UpdateEtd(DateTimeOffset? etd)
    {
        if (Etd == etd) return;
        Etd = etd;
    }
    public void RecordAtd(DateTimeOffset atd)
    {
        if (Atd == atd) return;
        Atd = atd;
    }
    public void RecordOffBlock(DateTimeOffset offBlock)
    {
        if (OffBlock == offBlock) return;
        OffBlock = offBlock;
    }
    public void RecordTakeOff(DateTimeOffset takeOff)
    {
        if (TakeOff == takeOff) return;
        TakeOff = takeOff;
    }
    public void RecordFinalCall(DateTimeOffset finalCall)
    {
        if (FinalCall == finalCall) return;
        FinalCall = finalCall;
    }
    public void LinkArrivalFlight(long arrivalFlightId)
    {
        if (ArrivalFlightId == arrivalFlightId) return;
        ArrivalFlightId = arrivalFlightId;
    }
    public void ClearArrivalLink()
    {
        if (ArrivalFlightId is null) return;
        ArrivalFlightId = null;
    }

    // Without a next airport the stop stays as it is; that of a direct flight follows the destination.
    public void UpdateDestination(string destinationAirportCode, string? nextAirportCode = null)
    {
        if (!string.IsNullOrWhiteSpace(nextAirportCode))
            NextAirportCode = nextAirportCode;
        else if (NextAirportCode == DestinationAirportCode)
            NextAirportCode = destinationAirportCode;
        DestinationAirportCode = destinationAirportCode;
    }

    public void AddCodeShare(string airlineCode, string flightNumber)
        => _codeShares.Add(OpsDepartureCodeShare.Create(Id, airlineCode, flightNumber));

    // Code-less placeholder — a rule requires N of this resource, but which physical
    // counter/belt/gate is assigned is left to the operator via the Resources tab. Returns the
    // created row so the caller can apply tenant-configured defaults (plan window, status) on top.
    public OpsCounter AddCounter(string? code = null)
    {
        var counter = OpsCounter.Create(Id, code);
        _opsCounters.Add(counter);
        return counter;
    }

    public OpsDepartureBelt AddBelt(string? code = null)
    {
        var belt = OpsDepartureBelt.Create(Id, code);
        _opsBelts.Add(belt);
        return belt;
    }

    public OpsDepartureGate AddGate(string? code = null)
    {
        var gate = OpsDepartureGate.Create(Id, code);
        _opsGates.Add(gate);
        return gate;
    }

    public OpsFlightParkPosition AddParkPosition(DateTimeOffset beginPlan, DateTimeOffset endPlan)
    {
        var parkPosition = OpsFlightParkPosition.CreateForDeparture(Id, beginPlan, endPlan, _parkPositions.Count + 1);
        _parkPositions.Add(parkPosition);
        return parkPosition;
    }
}

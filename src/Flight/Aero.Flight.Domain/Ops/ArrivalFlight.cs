using Aero.Flight.Domain.Ops.Delays;
using Aero.Flight.Domain.Ops.Passengers;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Domain.Ops.Services;

namespace Aero.Flight.Domain.Ops;

public sealed class ArrivalFlight : OpsFlight
{
    private readonly List<OpsArrivalPassenger> _passengers = [];
    private readonly List<OpsArrivalBelt> _opsBelts = [];
    private readonly List<OpsArrivalGate> _opsGates = [];
    private readonly List<OpsArrivalService> _services = [];
    private readonly List<OpsArrivalCodeShare> _codeShares = [];
    private readonly List<OpsArrivalDelay> _delays = [];
    private readonly List<OpsFlightParkPosition> _parkPositions = [];
    public long? DepartureFlightId { get; private set; }
    public DateTimeOffset Sta { get; private set; }
    public DateTimeOffset? Eta { get; private set; }
    public DateTimeOffset? Ata { get; private set; }
    public DateTimeOffset? TouchDown { get; private set; }
    public DateTimeOffset? OnBlock { get; private set; }
    public string OriginAirportCode { get; private set; } = string.Empty;
    // The last stop before this airport; the origin itself for a direct flight.
    public string PreviousAirportCode { get; private set; } = string.Empty;
    public string? DivertAirportCode { get; private set; }
    public bool IsDivertedFlight { get; private set; }
    // Derived from the actual OpsArrivalGate/OpsArrivalBelt rows — not stored — so there's no way
    // for these to drift from what's really assigned. See ResourceRollup.
    public string? Gates => ResourceRollup.Codes(_opsGates);
    public string? GateStatusCode => ResourceRollup.StatusCode(_opsGates);
    public DateTimeOffset? DeboardingBegin => ResourceRollup.Begin(_opsGates);
    public DateTimeOffset? DeboardingEnd => ResourceRollup.End(_opsGates);
    public string? Belts => ResourceRollup.Codes(_opsBelts);
    public string? BeltStatusCode => ResourceRollup.StatusCode(_opsBelts);
    public DateTimeOffset? BeltBegin => ResourceRollup.Begin(_opsBelts);
    public DateTimeOffset? BeltLastBag { get; private set; }
    public DateTimeOffset? BeltEnd => ResourceRollup.End(_opsBelts);
    public DateTimeOffset FlightDateTime => Eta ?? Sta;

    public IReadOnlyCollection<OpsArrivalPassenger> Passengers => _passengers;
    public IReadOnlyCollection<OpsArrivalBelt> OpsBelts => _opsBelts;
    public IReadOnlyCollection<OpsArrivalGate> OpsGates => _opsGates;
    public IReadOnlyCollection<OpsArrivalService> Services => _services;
    public IReadOnlyCollection<OpsArrivalCodeShare> CodeShares => _codeShares;
    public IReadOnlyCollection<OpsArrivalDelay> Delays => _delays;
    public IReadOnlyCollection<OpsFlightParkPosition> ParkPositions => _parkPositions;
    private ArrivalFlight() { }

    private ArrivalFlight(string airlineCode, string flightNumber, DateTimeOffset sta, string originAirportCode, string countryType, string? previousAirportCode)
        : base(airlineCode, flightNumber, countryType)
    {
        Sta = sta;
        UpdateFlightDate(sta);
        OriginAirportCode = originAirportCode;
        PreviousAirportCode = string.IsNullOrWhiteSpace(previousAirportCode) ? originAirportCode : previousAirportCode;
    }

    public static ArrivalFlight Create(string airlineCode, string flightNumber, DateTimeOffset sta, string originAirportCode,
        string countryType, string? previousAirportCode = null)
        => new(airlineCode, flightNumber, sta, originAirportCode, countryType, previousAirportCode);

    public void UpdateSta(DateTimeOffset sta)
    {
        if (Sta == sta) return;
        Sta = sta;
        UpdateFlightDate(sta);
    }
    public void UpdateEta(DateTimeOffset? eta)
    {
        if (Eta == eta) return;
        Eta = eta;
    }
    public void RecordTouchDown(DateTimeOffset? touchDown)
    {
        if (TouchDown == touchDown) return;
        TouchDown = touchDown;
    }
    public void RecordAta(DateTimeOffset ata)
    {
        if (Ata == ata) return;
        Ata = ata;
    }
    public void RecordOnBlock(DateTimeOffset onBlock)
    {
        if (OnBlock == onBlock) return;
        OnBlock = onBlock;
    }

    public void LinkDepartureFlight(long departureFlightId)
    {
        if (DepartureFlightId == departureFlightId) return;
        DepartureFlightId = departureFlightId;
    }
    public void ClearDepartureLink()
    {
        if (DepartureFlightId is null) return;
        DepartureFlightId = null;
    }
    // Without a previous airport the stop stays as it is; that of a direct flight follows the origin.
    public void UpdateOrigin(string originAirportCode, string? divertAirportCode = null, string? previousAirportCode = null)
    {
        if (!string.IsNullOrWhiteSpace(previousAirportCode))
            PreviousAirportCode = previousAirportCode;
        else if (PreviousAirportCode == OriginAirportCode)
            PreviousAirportCode = originAirportCode;
        OriginAirportCode = originAirportCode;

        if (DivertAirportCode != divertAirportCode)
            DivertAirportCode = divertAirportCode;
    }

    public void UpdateIsDivertedFlight(bool isDivertedFlight)
    {
        if (IsDivertedFlight == isDivertedFlight) return;
        IsDivertedFlight = isDivertedFlight;
    }

    public void AddCodeShare(string airlineCode, string flightNumber)
        => _codeShares.Add(OpsArrivalCodeShare.Create(Id, airlineCode, flightNumber));

    // Code-less placeholder — a rule requires N of this resource, but which physical
    // belt/gate is assigned is left to the operator via the Resources tab. Returns the created row
    // so the caller can apply tenant-configured defaults (plan window, status) on top.
    public OpsArrivalBelt AddBelt(string? code = null)
    {
        var belt = OpsArrivalBelt.Create(Id, code);
        _opsBelts.Add(belt);
        return belt;
    }

    public OpsArrivalGate AddGate(string? code = null)
    {
        var gate = OpsArrivalGate.Create(Id, code);
        _opsGates.Add(gate);
        return gate;
    }

    public OpsFlightParkPosition AddParkPosition(DateTimeOffset beginPlan, DateTimeOffset endPlan)
    {
        var parkPosition = OpsFlightParkPosition.CreateForArrival(Id, beginPlan, endPlan, _parkPositions.Count + 1);
        _parkPositions.Add(parkPosition);
        return parkPosition;
    }
}

using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Domain.Elements;

namespace Aero.TextMessageParser.Application.Parsers.Messages.Bsms;

/// <summary>
/// Ties the elements of a BPM to its bags (RP1745 5.6: the .F/.U/.N/.Q groups repeat). The elements are read in message
/// order. .F opens a flight context and .U sets the current load unit; .N and .B name the bags of a group, which takes the
/// flight and unit of that moment; every other element (.Q, .X, .S, .P, .L, .W, ...) after them belongs to the group, and
/// the next .N or .B then opens a new one. An element before the first bag of a group belongs to that group. .V and .J are
/// message-wide. .I and .O written before the bags also hold for the later groups of the same .F that have none.
/// </summary>
internal static class BpmGroups
{
    private sealed class Group
    {
        public List<ElementResult> Bags { get; } = [];
        public List<ElementResult> Details { get; } = [];
        public List<ElementResult> FlightsBeforeBags { get; } = [];
        public bool HasDetailsAfterBags { get; set; }
    }

    /// <summary>One entry per bag and flight; a unit no bag was in (a container move) gives an entry without a bag.</summary>
    public static List<DepartureBagDto> Split(long messageId, IReadOnlyList<ElementResult> inMessageOrder)
    {
        ElementResult[] messageWide = [.. inMessageOrder.Where(r => r.Element is BaggageSourceElement or ElementJ)];
        var entries = new List<DepartureBagDto>();
        var units = new List<(ElementResult Unit, ElementResult? Flight)>();
        var usedUnits = new HashSet<ElementResult>(ReferenceEqualityComparer.Instance);
        var inheritedFlights = new List<ElementResult>();
        ElementResult? flight = null;
        ElementResult? unit = null;
        var group = new Group();

        foreach (var result in inMessageOrder)
        {
            switch (result.Element)
            {
                case BaggageSourceElement or ElementJ:
                    break;
                case OutboundFlightElement:
                    Close();
                    flight = result;
                    unit = null;
                    inheritedFlights.Clear();
                    break;
                case ElementU:
                    Close();
                    unit = result;
                    units.Add((result, flight));
                    break;
                case BagTagElement or ElementB:
                    if (group.HasDetailsAfterBags)
                        Close();
                    group.Bags.Add(result);
                    break;
                default:
                    if (group.Bags.Count > 0)
                        group.HasDetailsAfterBags = true;
                    else if (result.Element is InboundFlightElement or OnwardFlightElement)
                        group.FlightsBeforeBags.Add(result);
                    group.Details.Add(result);
                    break;
            }
        }
        Close();

        foreach (var movedOnItsOwn in units.Where(u => !usedUnits.Contains(u.Unit)).GroupBy(u => u.Flight))
            entries.Add(Map([.. movedOnItsOwn.Select(u => u.Unit)], movedOnItsOwn.Key));

        return Merge(entries);

        // Emits the current group when it names bags. Otherwise its elements wait for the bags that follow.
        void Close()
        {
            if (group.Bags.Count == 0)
                return;

            if (unit is not null)
                usedUnits.Add(unit);
            if (group.FlightsBeforeBags.Count > 0)
            {
                inheritedFlights.Clear();
                inheritedFlights.AddRange(group.FlightsBeforeBags);
            }
            List<ElementResult> elements = [.. group.Details, .. group.Bags];
            if (!group.Details.Any(r => r.Element is InboundFlightElement or OnwardFlightElement))
                elements.AddRange(inheritedFlights);
            if (unit is not null)
                elements.Add(unit);

            var dto = Map(elements, flight) with
            {
                Screening = [.. group.Details.Select(r => r.Element).OfType<ElementX>().Select(x => new ScreeningDto(x.SecurityScreenInstruction,
                    x.SecurityScreenResult, x.SecurityScreenResultReason, x.SecurityScreenMethod, x.Autograph, x.FreeText))]
            };
            foreach (var tag in BagMessageRouting.TagsOf(dto))
            {
                entries.Add(dto with
                {
                    BagTags = [tag],
                    Irregularities = [.. (dto.Irregularities ?? [])
                        .Where(b => BagMessageRouting.TagsOf(b).Contains(tag))
                        .Select(b => new BagIrregularityDto(b.StatusCode, tag, "001"))]
                });
            }
            group = new Group();
        }

        DepartureBagDto Map(List<ElementResult> elements, ElementResult? groupFlight)
        {
            if (groupFlight is not null)
                elements.Add(groupFlight);
            return BsmMapper.ToDepartureBag(messageId, [.. messageWide, .. elements], "BPM");
        }
    }

    // A bag named twice for the same flight is one entry (one event per message, bag and flight). A mention without a flight
    // joins the mention with one.
    private static List<DepartureBagDto> Merge(List<DepartureBagDto> entries)
    {
        var merged = new List<DepartureBagDto>(entries.Count);
        foreach (var entry in entries)
        {
            var index = entry.BagTags.Count == 0 ? -1 : merged.FindIndex(m => SameBag(m, entry));
            if (index < 0)
                merged.Add(entry);
            else
                merged[index] = Combine(merged[index], entry);
        }
        return merged;
    }

    private static bool SameBag(DepartureBagDto a, DepartureBagDto b)
    {
        if (a.BagTags.Count == 0 || a.BagTags[0] != b.BagTags[0])
            return false;
        var first = FlightOf(a);
        var second = FlightOf(b);
        return first == second || first.Number.Length == 0 || second.Number.Length == 0;
    }

    // The flight the event of the entry is stored under: the last .I on the arrival side, else .F.
    private static (string Airline, string Number, string Date) FlightOf(DepartureBagDto d) =>
        BagMessageRouting.SideOf(d) == BagSide.Arrival
            ? (d.Inbounds![^1].AirlineCode, d.Inbounds[^1].FlightNumber, d.Inbounds[^1].FlightIataDate)
            : (d.AirlineCode, d.FlightNumber, d.FlightIataDate);

    // Lists are joined; for the single values the later mention wins when it has one.
    private static DepartureBagDto Combine(DepartureBagDto earlier, DepartureBagDto later)
    {
        var withFlight = later.FlightNumber.Length > 0 ? later : earlier;
        var withPassenger = later.PassengerName.Length > 0 || later.PassengerStatus != default ? later : earlier;
        return later with
        {
            AirlineCode = withFlight.AirlineCode,
            FlightNumber = withFlight.FlightNumber,
            FlightIataDate = withFlight.FlightIataDate,
            Destination = withFlight.Destination,
            AuthorityToLoad = withPassenger.AuthorityToLoad,
            AuthorityToTransport = withPassenger.AuthorityToTransport,
            BagTagStatus = withPassenger.BagTagStatus,
            PassengerStatus = withPassenger.PassengerStatus,
            PassengerName = withPassenger.PassengerName,
            PassengerSecurityNumber = withPassenger.PassengerSecurityNumber,
            PassengerSequenceNumber = withPassenger.PassengerSequenceNumber,
            PassengerClass = withPassenger.PassengerClass,
            PassengerProfileStatus = withPassenger.PassengerProfileStatus,
            SeatNumber = withPassenger.SeatNumber,
            BaggageWeight = later.BaggageWeight ?? earlier.BaggageWeight,
            PnrAddress = later.PnrAddress ?? earlier.PnrAddress,
            Onwards = later.Onwards.Count > 0 ? later.Onwards : earlier.Onwards,
            Inbounds = later.Inbounds is { Count: > 0 } ? later.Inbounds : earlier.Inbounds,
            LoadUnits = [.. earlier.LoadUnits ?? [], .. later.LoadUnits ?? []],
            Irregularities = [.. earlier.Irregularities ?? [], .. later.Irregularities ?? []],
            LoadSequenceNumbers = [.. earlier.LoadSequenceNumbers ?? [], .. later.LoadSequenceNumbers ?? []],
            Screening = [.. earlier.Screening ?? [], .. later.Screening ?? []]
        };
    }
}

namespace Aero.Flight.Contracts.Responses.Flights;

public sealed record FlightLoadInfoResponse(
    int? PaxTransit,
    int? PaxAssistanceRequired,
    int? Pax1,
    int? Pax2,
    int? Pax3,
    int? CrewNumber,
    int? CrewCockpit,
    decimal? BaggageWeight,
    decimal? BaggageTotal,
    decimal? CargoWeight,
    decimal? MailWeight,
    decimal? TotalWeight,
    decimal? EquipmentWeight,
    decimal? CabinLuggage);

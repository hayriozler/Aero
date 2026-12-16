using Aero.Flight.Application.Interfaces;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Microsoft.EntityFrameworkCore;

namespace Aero.Flight.Application.OpsFlights.Commands;


internal sealed record CommonFlightUpdateFields(
    string? CallSign,
    int? CodeshareNumber,
    string FlightTypeCode,
    string? AircraftCode,
    string? AircraftTypeCode,
    string? OperatingAirlineCode,
    string? TerminalCode,
    string? ParkPositionCode,
    string? HandlingAgentCode,
    string? Comment,
    int? PaxTotal,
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

internal static class UpdateFlightSteps
{
    // The airline is a foreign key: an unknown code is refused here rather than by the database. The flight number, the
    // linked flight and the number-per-day rule do not depend on it.
    public static async Task<bool> TryApplyAirlineAsync(IFlightDbContext db, OpsFlight flight, string airlineCode, CancellationToken ct)
    {
        if (string.Equals(flight.AirlineCode, airlineCode, StringComparison.Ordinal))
            return true;
        if (!await db.Query<Airline>().AnyAsync(a => a.Id == airlineCode, ct))
            return false;

        flight.UpdateAirline(airlineCode);
        return true;
    }

    public static void ApplyFlightNumber(OpsFlight flight, string normalizedFlightNumber)
    {
        if (!string.Equals(flight.FlightNumber, normalizedFlightNumber, StringComparison.OrdinalIgnoreCase))
            flight.UpdateFlightNumber(normalizedFlightNumber);
    }

    public static void ApplyStatus(OpsFlight flight, string statusCode)
    {
        if (statusCode == FlightStatusCodes.Cancelled)
        {
            if (flight.Status != FlightStatusCodes.Cancelled)
                flight.Cancel(DateTimeOffset.UtcNow);
        }
        else
        {
            flight.FlightUpdateStatus(statusCode);
        }
    }

    public static void ApplyCommonFields(OpsFlight flight, CommonFlightUpdateFields f)
    {
        flight.UpdateCallSign(f.CallSign);
        flight.UpdateCodeshareNumber(f.CodeshareNumber);
        flight.UpdateFlightTypeCode(f.FlightTypeCode);
        flight.UpdateAircraft(f.AircraftCode, f.AircraftTypeCode, f.OperatingAirlineCode, null);
        flight.UpdateTerminal(f.TerminalCode);
        flight.UpdateParkPosition(f.ParkPositionCode);
        flight.UpdateHandling(f.HandlingAgentCode);
        flight.UpdateComment(f.Comment);
        flight.UpdatePaxCounts(f.PaxTotal, f.PaxTransit, f.PaxAssistanceRequired, f.Pax1, f.Pax2, f.Pax3, f.CrewNumber, f.CrewCockpit);
        flight.UpdateWeightData(f.BaggageWeight, f.BaggageTotal, f.CargoWeight, f.MailWeight, f.TotalWeight, f.EquipmentWeight, f.CabinLuggage);
    }

    // Only re-attempt linking when the registration itself changed — otherwise an operator who
    // deliberately unlinked two flights would have them silently re-linked by the next unrelated
    // edit (e.g. a schedule change).
    public static Task RelinkIfAircraftChangedAsync(string? previousAircraftCode, string? newAircraftCode,
        Func<CancellationToken, Task> relink, CancellationToken ct)
        => string.Equals(previousAircraftCode, newAircraftCode, StringComparison.OrdinalIgnoreCase)
            ? Task.CompletedTask
            : relink(ct);
}

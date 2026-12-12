using System.Globalization;

namespace Aero.TextMessageParser.Domain;

/// <summary>One passenger; the bags of the passenger point to it (one passenger, many bags).</summary>
public sealed class ParsedPassenger
{
    private ParsedPassenger() { }

    public long Id { get; private set; }
    /// <summary>Unique key, see <see cref="BuildKey"/>.</summary>
    public string PassengerKey { get; private set; } = null!;
    /// <summary>The booking reference of the .L element, when the message had one.</summary>
    public string? PnrAddress { get; private set; }
    public string Name { get; private set; } = null!;
    public string AirlineCode { get; private set; } = string.Empty;
    public string FlightNumber { get; private set; } = string.Empty;
    public string FlightDate { get; private set; } = string.Empty;
    /// <summary><see cref="FlightDate"/> with its year, see <see cref="FlightDateResolver"/>; null when it could not be read.</summary>
    public DateOnly? FlightDay { get; private set; }
    public char? Status { get; private set; }
    public string? SequenceNumber { get; private set; }
    public string? SecurityNumber { get; private set; }
    public char? Class { get; private set; }
    public char? ProfileStatus { get; private set; }
    public string? SeatNumber { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    /// <summary>
    /// A passenger is keyed on the PNR (.L) when the message has one, otherwise on name + flight. The name and the flight are
    /// part of the PNR key as well, because one PNR can hold several passengers (a family) and they must not be merged.
    /// The flight date in the key is the full date (2026-11-12), or the message text when it has no full date.
    /// </summary>
    public static string BuildKey(string? pnrAddress, string name, string airlineCode, string flightNumber, string flightDate,
        DateOnly? flightDay)
    {
        var date = flightDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? flightDate;
        var flight = $"{airlineCode}{flightNumber}/{date}";
        var normalizedName = name.Trim().ToUpperInvariant();
        return string.IsNullOrWhiteSpace(pnrAddress)
            ? $"N|{normalizedName}|{flight}"
            : $"P|{pnrAddress.Trim().ToUpperInvariant()}|{normalizedName}|{flight}";
    }

    public static ParsedPassenger Create(string key, string name, string? pnrAddress, string airlineCode, string flightNumber, string flightDate,
        DateOnly? flightDay) =>
        new()
        {
            PassengerKey = key,
            Name = name,
            PnrAddress = string.IsNullOrWhiteSpace(pnrAddress) ? null : pnrAddress.Trim(),
            AirlineCode = airlineCode,
            FlightNumber = flightNumber,
            FlightDate = flightDate,
            FlightDay = flightDay,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

    /// <summary>A value the message does not carry keeps its current value.</summary>
    public void Apply(char? status, string? sequenceNumber, string? securityNumber, char? passengerClass, char? profileStatus, string? seatNumber)
    {
        Status = status ?? Status;
        SequenceNumber = Keep(sequenceNumber, SequenceNumber);
        SecurityNumber = Keep(securityNumber, SecurityNumber);
        Class = passengerClass ?? Class;
        ProfileStatus = profileStatus ?? ProfileStatus;
        SeatNumber = Keep(seatNumber, SeatNumber);
        UpdatedAtUtc = DateTime.UtcNow;
    }

    private static string? Keep(string? incoming, string? current) => string.IsNullOrWhiteSpace(incoming) ? current : incoming;
}

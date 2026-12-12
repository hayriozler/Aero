using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Api.Tests.Parsing;

public class FlightDateResolverTests
{
    private static string? Resolve(string? flightDate, string receivedUtc) =>
        FlightDateResolver.Resolve(flightDate, DateTime.Parse(receivedUtc, System.Globalization.CultureInfo.InvariantCulture))
            ?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Theory(DisplayName = "Flight date: ddMMM gets the year that puts it nearest to the receipt date")]
    [InlineData("12NOV", "2026-12-10T08:00:00", "2026-11-12")]
    [InlineData("31DEC", "2027-01-01T00:10:00", "2026-12-31")] // yesterday, last year
    [InlineData("01JAN", "2026-12-31T23:59:59", "2027-01-01")] // tomorrow, next year
    [InlineData("31DEC", "2026-12-31T12:00:00", "2026-12-31")]
    [InlineData("01JAN", "2028-07-02T00:00:00", "2029-01-01")] // 183 days both ways: the later date
    [InlineData("01JAN", "2028-07-01T00:00:00", "2028-01-01")]
    public void Nearest_year(string flightDate, string received, string expected) =>
        Check.Equal(expected, Resolve(flightDate, received), $"{flightDate} received {received}.");

    [Theory(DisplayName = "Flight date: 29FEB exists only in a leap year; without one in year -1 to +1 there is no date")]
    [InlineData("2028-02-29T10:00:00", "2028-02-29")]
    [InlineData("2028-03-01T10:00:00", "2028-02-29")]
    [InlineData("2027-03-01T10:00:00", "2028-02-29")]
    [InlineData("2029-01-10T10:00:00", "2028-02-29")]
    [InlineData("2026-06-01T10:00:00", null)]
    [InlineData("2030-03-01T10:00:00", null)]
    public void Leap_day(string received, string? expected) => Check.Equal(expected, Resolve("29FEB", received), received);

    [Theory(DisplayName = "Flight date: text that is not a date gives no date")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1NOV")]
    [InlineData("12NOV1")]
    [InlineData("00JAN")]
    [InlineData("32JAN")]
    [InlineData("31APR")]
    [InlineData("12XXX")]
    [InlineData("12nov")]
    [InlineData("AANOV")]
    [InlineData(" 2NOV")]
    public void Unreadable(string? flightDate) => Check.True(Resolve(flightDate, "2026-12-10T08:00:00") is null, $"'{flightDate}'.");
}

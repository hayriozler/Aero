using Aero.Flight.Application.OpsFlights.Queries;

namespace Aero.Flight.Tests;

public class FlightDateWindowTests
{
    private static readonly DateOnly _today = new(2026, 12, 5);

    [Fact]
    public void Without_dates_the_list_shows_today_and_the_default_days_after_it() =>
        Assert.Equal((_today, _today.AddDays(1)), FlightDateWindow.Resolve(null, null, _today, defaultDays: 1, maxDays: 31));

    [Fact]
    public void A_missing_bound_is_the_default_days_from_the_other()
    {
        var from = new DateOnly(2026, 11, 1);
        Assert.Equal((from, from.AddDays(2)), FlightDateWindow.Resolve(from, null, _today, defaultDays: 2, maxDays: 31));
        Assert.Equal((from.AddDays(-2), from), FlightDateWindow.Resolve(null, from, _today, defaultDays: 2, maxDays: 31));
    }

    [Fact]
    public void A_range_longer_than_the_maximum_ends_the_maximum_after_its_start()
    {
        var from = new DateOnly(2026, 1, 1);
        Assert.Equal((from, from.AddDays(31)), FlightDateWindow.Resolve(from, new DateOnly(2026, 12, 31), _today, defaultDays: 1, maxDays: 31));
    }

    [Fact]
    public void A_range_within_the_maximum_is_kept()
    {
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 10);
        Assert.Equal((from, to), FlightDateWindow.Resolve(from, to, _today, defaultDays: 1, maxDays: 31));
    }
}

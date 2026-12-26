using Aero.Flight.Application.Datasets;
using Aero.Flight.Contracts.Datasets;

namespace Aero.Flight.Tests;

public class DatasetValidatorTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 26, 8, 0, 0, TimeSpan.Zero);
    private static readonly string _id = Guid.NewGuid().ToString();

    private static DatasetRequest Flights(DatasetFilters? filters = null, string dataset = "flights") => new(
        1, _id, "ltba", dataset, new DatasetReplyTo("fids"), _now,
        filters ?? new DatasetFilters(new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 27), "A"));

    private static List<DatasetErrorDetail> Shape(DatasetRequest request, string tenant = "ltba", string? service = "fids", string? id = null) =>
        DatasetRequestValidator.ValidateShape(request, tenant, service, id, _now);

    private static string[] Fields(List<DatasetErrorDetail> errors) => [.. errors.Select(e => e.Field)];

    [Fact]
    public void A_valid_flights_request_has_no_violations() => Assert.Empty(Shape(Flights()));

    [Theory]
    [InlineData(3, true)]
    [InlineData(0, true)]
    [InlineData(4, false)]
    [InlineData(-1, false)]
    public void The_window_is_at_most_three_days_as_a_difference_of_the_dates(int days, bool valid)
    {
        var start = new DateOnly(2026, 12, 25);
        var errors = Shape(Flights(new DatasetFilters(start, start.AddDays(days), "D")));
        Assert.Equal(valid, errors.Count == 0);
        if (days > 3)
            Assert.Equal(DatasetDetailCodes.RangeTooLong, Assert.Single(errors).Code);
        if (days < 0)
            Assert.Equal(DatasetDetailCodes.EndBeforeStart, Assert.Single(errors).Code);
    }

    [Fact]
    public void Dates_and_direction_are_required()
    {
        var errors = Shape(Flights(new DatasetFilters()));
        Assert.Equal(["filters.startDate", "filters.endDate", "filters.direction"], Fields(errors));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("d")]
    public void Direction_is_a_or_d_in_either_case(string direction) =>
        Assert.Empty(Shape(Flights(new DatasetFilters(new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 26), direction))));

    [Fact]
    public void Another_direction_is_refused() =>
        Assert.Equal("filters.direction", Assert.Single(Shape(Flights(new DatasetFilters(new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 26), "X")))).Field);

    [Fact]
    public void Resources_must_be_known_and_listed_once()
    {
        var filters = new DatasetFilters(new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 26), "A", Resources: ["Gate", "gate", "Door"]);
        var errors = Shape(Flights(filters));
        Assert.Equal(["filters.resources[1]", "filters.resources[2]"], Fields(errors));
        Assert.Equal([DatasetDetailCodes.Duplicate, DatasetDetailCodes.UnknownValue], errors.Select(e => e.Code));
    }

    [Fact]
    public void More_than_twenty_statuses_are_refused()
    {
        var statuses = Enumerable.Range(0, 21).Select(i => $"S{i}").ToList();
        var errors = Shape(Flights(new DatasetFilters(new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 26), "A", Statuses: statuses)));
        Assert.Equal(DatasetDetailCodes.TooMany, Assert.Single(errors).Code);
    }

    [Fact]
    public void Every_violation_is_reported_together()
    {
        var request = new DatasetRequest(1, "not-a-guid", "other", "boats", new DatasetReplyTo(null), null, null);
        Assert.Equal(["requestId", "tenant", "reply.service", "dataset"], Fields(Shape(request)));
    }

    [Fact]
    public void The_headers_must_agree_with_the_body()
    {
        var errors = Shape(Flights(), service: "scanner", id: Guid.NewGuid().ToString());
        Assert.Equal(["requestId", "reply.service"], Fields(errors));
        Assert.All(errors, e => Assert.Equal(DatasetDetailCodes.Mismatch, e.Code));
    }

    [Fact]
    public void Statuses_and_flight_types_must_be_those_of_the_tenant()
    {
        var lookups = new DatasetLookups(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SKD", "CNL" },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "J" });
        var filters = new DatasetFilters(new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 26), "A",
            FlightTypeCodes: ["j", "Z"], Statuses: ["skd", "XXX"]);
        var errors = DatasetRequestValidator.ValidateValues(Flights(filters), lookups);
        Assert.Equal(["filters.statuses[1]", "filters.flightTypeCodes[1]"], Fields(errors));
    }

    [Fact]
    public void Metadata_names_must_be_known_and_since_is_not_supported_yet()
    {
        var filters = new DatasetFilters(Names: ["airports", "boats", "airports"], Since: _now.AddDays(-1));
        var errors = Shape(Flights(filters, "metadata"));
        Assert.Equal(["filters.names[1]", "filters.names[2]", "filters.since"], Fields(errors).Order());
        Assert.Equal(DatasetDetailCodes.NotSupported, errors[^1].Code);
    }

    [Fact]
    public void A_metadata_request_with_no_names_is_valid() => Assert.Empty(Shape(Flights(new DatasetFilters(), "metadata")));
}

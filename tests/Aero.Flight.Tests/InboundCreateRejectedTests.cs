using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Flight.Application.OpsFlights.InboundProcessors;
using Aero.Flight.Domain.Ops;
using Microsoft.Extensions.Logging;

namespace Aero.Flight.Tests;

public class InboundCreateRejectedTests
{
    private const string _arrival = """{"flightNumber":"100","airlineCode":"TK","sta":"2026-12-02T10:00:00Z","originAirportCode":"LHR","flightTypeCode":"J"}""";
    private const string _departure = """{"flightNumber":"101","airlineCode":"TK","std":"2026-12-02T10:00:00Z","destinationAirportCode":"LHR","flightTypeCode":"J"}""";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Rejects(CreateFlightOutcome outcome) : IFlightCreationService
    {
        public Task<(CreateFlightOutcome Outcome, ArrivalFlight? Flight)> CreateArrivalAsync(ArrivalFlightCreationInput input, CancellationToken ct) =>
            Task.FromResult((outcome, (ArrivalFlight?)null));

        public Task<(CreateFlightOutcome Outcome, DepartureFlight? Flight)> CreateDepartureAsync(DepartureFlightCreationInput input, CancellationToken ct) =>
            Task.FromResult((outcome, (DepartureFlight?)null));
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    [Theory(DisplayName = "A flight the create rejects is logged as a warning; a created one is not")]
    [InlineData(CreateFlightOutcome.DuplicateFlight, 1)]
    [InlineData(CreateFlightOutcome.Created, 0)]
    public async Task Rejected_create_is_logged(CreateFlightOutcome outcome, int warnings)
    {
        var arrivalLog = new CapturingLogger<ArrivalFlightCreatedProcessor>();
        var departureLog = new CapturingLogger<DepartureFlightCreatedProcessor>();

        await new ArrivalFlightCreatedProcessor(null!, new Rejects(outcome), arrivalLog).ProcessAsync(_arrival, Ct);
        await new DepartureFlightCreatedProcessor(null!, new Rejects(outcome), departureLog).ProcessAsync(_departure, Ct);

        foreach (var (entries, number) in new[] { (arrivalLog.Entries, "100"), (departureLog.Entries, "101") })
        {
            Assert.Equal(warnings, entries.Count);
            Assert.All(entries, e =>
            {
                Assert.Equal(LogLevel.Warning, e.Level);
                Assert.Contains($"TK{number}", e.Text);
                Assert.Contains("DuplicateFlight", e.Text);
            });
        }
    }
}

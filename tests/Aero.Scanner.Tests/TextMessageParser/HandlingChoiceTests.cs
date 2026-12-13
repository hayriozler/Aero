using Aero.Scanner.Application.Flights;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.HandlingContracts;
using Aero.Scanner.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Tests.TextMessageParser;

/// <summary>Which handling company a flight of the flight system gets (PostgreSQL, Docker).</summary>
[Trait("Kind", "Postgres")]
// Alone: these save through the audit interceptor, see ScannerInboxCollection.
[Collection(nameof(ScannerInboxTests))]
public class HandlingChoiceTests(ScannerPostgresFixture postgres) : IClassFixture<ScannerPostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime _at = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    private sealed class UtcStation : ITenantTimeZone
    {
        public DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(utc);
        public DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local, DateTimeKind.Utc);
    }

    [Fact(DisplayName = "A contract for the flight number wins over the airline's, the newest among equals; others do not count")]
    public async Task Choice_between_contracts()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using (var seed = ScannerPostgresFixture.CreateContext(cs))
        {
            foreach (var code in new[] { "OLD", "NEW", "NUM", "OFF", "OUT" })
                seed.CompanySet.Add(Company.Create(code, code, CompanyType.HandlingAgent));
            await seed.SaveChangesAsync(Ct);

            // Saved one by one: "newest" goes by the time of saving.
            async Task ContractAsync(string airline, string company, int fromDays, int toDays, string? number = null, bool active = true)
            {
                var contract = AirlineHandlingContract.Create(airline, company, _at.AddDays(fromDays), _at.AddDays(toDays));
                if (number is not null) contract.SetFlightNumbers([number]);
                if (!active) contract.Deactivate();
                seed.HandlingContractSet.Add(contract);
                await seed.SaveChangesAsync(Ct);
                await Task.Delay(20, Ct);
            }

            await ContractAsync("TK", "NUM", -1, 1, number: "TK0007");
            await ContractAsync("TK", "OLD", -1, 1);
            await ContractAsync("TK", "NEW", -1, 1);
            await ContractAsync("TK", "OFF", -1, 1, active: false);
            await ContractAsync("TK", "OUT", 5, 9);
        }

        await using (var db = ScannerPostgresFixture.CreateContext(cs))
        {
            SyncedFlight Flight(string id, string airline, string number) =>
                new("Departure", id, airline, number, _at, null, "JFK", null, null, null, null, null);
            await new FlightSyncService(db, new UtcStation(), ScannerPostgresFixture.Inbox(db))
                .ApplyAsync([Flight("1", "TK", "7"), Flight("2", "TK", "8"), Flight("3", "LH", "7")], Ct);
        }

        await using var check = ScannerPostgresFixture.CreateContext(cs);
        var handlers = await check.DepartureFlightSet.ToDictionaryAsync(f => f.RemoteSystemId, f => f.HandlingCompanyCode, Ct);
        Assert.Equal("NUM", handlers["1"]);
        Assert.Equal("NEW", handlers["2"]);
        Assert.True(string.IsNullOrEmpty(handlers["3"]));
    }
}

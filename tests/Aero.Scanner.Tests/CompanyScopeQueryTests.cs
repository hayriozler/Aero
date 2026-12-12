using Aero.Scanner.Api.Extensions;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Tests;

// Runs the real OwnedBy filters (flights and containers) against the EF InMemory provider with a small
// context, since AeroScanDataContext carries PostgreSQL specific configuration.
public class CompanyScopeQueryTests
{
    private sealed class MiniContext(DbContextOptions<MiniContext> options) : DbContext(options)
    {
        public DbSet<DepartureFlight> Flights => Set<DepartureFlight>();
        public DbSet<ArrivalFlight> ArrivalFlights => Set<ArrivalFlight>();
        public DbSet<Container> Containers => Set<Container>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<DepartureFlight>(b =>
            {
                b.Ignore(f => f.HandlingCompany);
                b.Ignore(f => f.ReconciliationRecords);
                b.Ignore(f => f.LatestReconciliation);
            });
            modelBuilder.Entity<ArrivalFlight>(b =>
            {
                b.Ignore(f => f.HandlingCompany);
                b.Ignore(f => f.ReconciliationRecords);
                b.Ignore(f => f.LatestReconciliation);
            });
        }
    }

    private static (MiniContext Db, int CelebiFlight, int HavasFlight, int UnassignedFlight) Seed()
    {
        var options = new DbContextOptionsBuilder<MiniContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new MiniContext(options);

        var dep = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        DepartureFlight Flight(string number, string? company)
        {
            var f = DepartureFlight.Create("R" + number, "TK", number, "LHR", "LHR", dep, DateOnly.FromDateTime(dep), null);
            f.SetCountryType("D");
            if (company is not null) f.SetHandlingCompany(company);
            return f;
        }

        var celebi = Flight("1", "CLB");
        var havas = Flight("2", "HVS");
        var none = Flight("3", null);
        db.Flights.AddRange(celebi, havas, none);

        var arrCelebi = ArrivalFlight.Create("A1", "TK", "10", "LHR", "LHR", dep, DateOnly.FromDateTime(dep), null);
        arrCelebi.SetCountryType("D");
        arrCelebi.SetHandlingCompany("CLB");
        var arrHavas = ArrivalFlight.Create("A2", "TK", "11", "LHR", "LHR", dep, DateOnly.FromDateTime(dep), null);
        arrHavas.SetCountryType("D");
        arrHavas.SetHandlingCompany("HVS");
        db.ArrivalFlights.AddRange(arrCelebi, arrHavas);
        db.SaveChanges();

        db.Containers.AddRange(
            Container.Create(celebi.Id, "AKE1", "AKE", "OPEN", "B", "LHR"),
            Container.Create(havas.Id, "AKE2", "AKE", "OPEN", "B", "LHR"),
            Container.Create(none.Id, "AKE3", "AKE", "OPEN", "B", "LHR"));
        db.SaveChanges();

        return (db, celebi.Id, havas.Id, none.Id);
    }

    private static CompanyScope Operator() => CompanyScope.From("AirportOperator", "TAV");
    private static CompanyScope Agent(string code) => CompanyScope.From("HandlingAgent", code);

    [Fact]
    public void Operator_sees_every_departure_flight()
    {
        var (db, _, _, _) = Seed();
        Assert.Equal(3, db.Flights.OwnedBy(Operator()).Count());
    }

    [Fact]
    public void Handling_agent_sees_only_own_departure_flights()
    {
        var (db, celebi, _, _) = Seed();

        var ids = db.Flights.OwnedBy(Agent("CLB")).Select(f => f.Id).ToList();

        Assert.Equal([celebi], ids);
    }

    [Fact]
    public void Handling_agent_cannot_find_another_companys_flight_by_id()
    {
        var (db, _, havas, unassigned) = Seed();
        var scope = Agent("CLB");

        Assert.Null(db.Flights.OwnedBy(scope).FirstOrDefault(f => f.Id == havas));
        Assert.Null(db.Flights.OwnedBy(scope).FirstOrDefault(f => f.Id == unassigned));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("HandlingAgent", null)]
    [InlineData("Unknown", "CLB")]
    public void Caller_without_company_sees_nothing(string? type, string? code)
    {
        var (db, _, _, _) = Seed();
        var scope = CompanyScope.From(type, code);

        Assert.Empty(db.Flights.OwnedBy(scope).ToList());
        Assert.Empty(db.ArrivalFlights.OwnedBy(scope).ToList());
        Assert.Empty(db.Containers.OwnedBy(scope, db.Flights).ToList());
    }

    [Fact]
    public void Arrival_flights_follow_the_same_rule()
    {
        var (db, _, _, _) = Seed();

        Assert.Equal(2, db.ArrivalFlights.OwnedBy(Operator()).Count());
        var own = db.ArrivalFlights.OwnedBy(Agent("HVS")).ToList();
        Assert.Single(own);
        Assert.Equal("HVS", own[0].HandlingCompanyCode);
    }

    [Fact]
    public void Operator_sees_every_container()
    {
        var (db, _, _, _) = Seed();
        Assert.Equal(3, db.Containers.OwnedBy(Operator(), db.Flights).Count());
    }

    [Fact]
    public void Handling_agent_sees_only_containers_of_own_flights()
    {
        var (db, celebi, _, _) = Seed();

        var containers = db.Containers.OwnedBy(Agent("CLB"), db.Flights).ToList();

        Assert.Single(containers);
        Assert.Equal(celebi, containers[0].FlightId);
    }

    [Fact]
    public void Handling_agent_cannot_find_another_companys_container_by_id()
    {
        var (db, _, havas, unassigned) = Seed();
        var foreign = db.Containers.Single(c => c.FlightId == havas).Id;
        var orphan = db.Containers.Single(c => c.FlightId == unassigned).Id;
        var scope = Agent("CLB");

        Assert.Null(db.Containers.OwnedBy(scope, db.Flights).FirstOrDefault(c => c.Id == foreign));
        Assert.Null(db.Containers.OwnedBy(scope, db.Flights).FirstOrDefault(c => c.Id == orphan));
        // The operator still reaches it.
        Assert.NotNull(db.Containers.OwnedBy(Operator(), db.Flights).FirstOrDefault(c => c.Id == foreign));
    }

    [Fact]
    public void Generic_filter_works_for_any_owning_code_selector()
    {
        var (db, _, _, _) = Seed();

        var viaGeneric = db.Flights.WhereOwnedBy(Agent("HVS"), f => f.HandlingCompanyCode).Count();

        Assert.Equal(1, viaGeneric);
    }
}

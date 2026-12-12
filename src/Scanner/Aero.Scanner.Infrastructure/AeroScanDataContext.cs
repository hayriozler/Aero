using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Domain.Aggregates.Bags;
using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Scanner.Domain.Aggregates.Containers;
using Aero.Scanner.Domain.Aggregates.Flights;
using Aero.Scanner.Domain.Aggregates.HandlingContracts;
using Aero.Scanner.Domain.Aggregates.HHTs;
using Aero.Scanner.Domain.Aggregates.Mappings;
using Aero.Scanner.Domain.Aggregates.Reconciliations;
using Aero.Scanner.Domain.Aggregates.Settings;
using Aero.Scanner.Domain.Aggregates.Tracking;
using Aero.Scanner.Domain.Aggregates.Users;
using Aero.Scanner.Domain.Audits;
using Aero.Shared.Infrastructure.Persistence;
using Aero.Shared.Infrastructure.Persistence.Configuration;
using Aero.Shared.Messaging;
using Aero.Shared.Messaging.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Infrastructure;

public class AeroScanDataContext(DbContextOptions<AeroScanDataContext> options)
    : DataStoreContext(options), IScannerDbContext
{

    // Messages from other services
    public DbSet<InboxMessage> InboxMessageSet => Set<InboxMessage>();

    // Baggages
    public DbSet<ArrivalBag> ArrivalBagSet => Set<ArrivalBag>();
    public DbSet<ArrivalBagEvent> ArrivalBagEventSet => Set<ArrivalBagEvent>();
    public DbSet<ArrivalFlightReconciliation> ArrivalFlightReconciliationSet => Set<ArrivalFlightReconciliation>();
    public DbSet<ArrivalFlightPassenger> ArrivalFlightPassengerSet => Set<ArrivalFlightPassenger>();
    public DbSet<DepartureBag> DepartureBagSet => Set<DepartureBag>();
    public DbSet<DepartureBagEvent> DepartureBagEventSet => Set<DepartureBagEvent>();
    public DbSet<DepartureFlightReconciliation> DepartureFlightReconciliationSet => Set<DepartureFlightReconciliation>();
    public DbSet<DepartureFlightPassenger> DepartureFlightPassengerSet => Set<DepartureFlightPassenger>();

    // Tracking
    public DbSet<TrackingPoint> TrackingPointSet => Set<TrackingPoint>();
    public DbSet<TrackingPointAlias> TrackingPointAliasSet => Set<TrackingPointAlias>();
    public DbSet<BagTrackingEvent> BagTrackingEventSet => Set<BagTrackingEvent>();

    // Flights
    public DbSet<DepartureFlight> DepartureFlightSet => Set<DepartureFlight>();
    public DbSet<DepartureFlightLog> DepartureFlightLogSet => Set<DepartureFlightLog>();

    public DbSet<ArrivalFlight> ArrivalFlightSet => Set<ArrivalFlight>();
    public DbSet<ArrivalFlightLog> ArrivalFlightLogSet => Set<ArrivalFlightLog>();

    public DbSet<ReconciliationRecord> ReconciliationRecordSet => Set<ReconciliationRecord>();
    public DbSet<Container> ContainerSet => Set<Container>();


    // Reference data

    public DbSet<AirlineHandlingContract> HandlingContractSet => Set<AirlineHandlingContract>();
    public DbSet<AirlineHandlingContractFlightNumber> HandlingContractFlightSet => Set<AirlineHandlingContractFlightNumber>();
    public DbSet<Company> CompanySet => Set<Company>();
    public DbSet<ScannerUserProfile> UserProfileSet => Set<ScannerUserProfile>();
    public DbSet<HandheldTerminal> HandheldTerminalSet => Set<HandheldTerminal>();
    public DbSet<ContainerType> ContainerTypeSet => Set<ContainerType>();
    public DbSet<ContainerTypeClass> ContainerTypeClassSet => Set<ContainerTypeClass>();

    public DbSet<AirlineClassMap> AirlineClassMapSet => Set<AirlineClassMap>();
    public DbSet<ResourceStatusMap> ResourceStatusMapSet => Set<ResourceStatusMap>();
    public DbSet<FlightStatusMap> FlightStatusMapSet => Set<FlightStatusMap>();
    public DbSet<ArrivalDayOffset> ArrivalDayOffsetSet => Set<ArrivalDayOffset>();
    public DbSet<SystemConfiguration> SystemConfigurationSet => Set<SystemConfiguration>();


    // Audit logs
    public DbSet<AirlineClassMapLog> AirlineClassLogMapSet => Set<AirlineClassMapLog>();
    public DbSet<AirlineHandlingContractFlightNumberLog> AirlineHandlingContractFlightNumberLogSet => Set<AirlineHandlingContractFlightNumberLog>();
    public DbSet<AirlineHandlingContractLog> AirlineHandlingContractLogSet => Set<AirlineHandlingContractLog>();

    public DbSet<CompanyLog> CompanyLogSet => Set<CompanyLog>();
    public DbSet<ContainerLog> ContainerLogSet => Set<ContainerLog>();
    public DbSet<ContainerTypeLog> ContainerTypeLogSet => Set<ContainerTypeLog>();
    public DbSet<ContainerTypeClassLog> ContainerTypeClassLogSet => Set<ContainerTypeClassLog>();

    public DbSet<HandheldTerminalLog> HandheldTerminalLogSet => Set<HandheldTerminalLog>();
    public DbSet<ResourceStatusMapLog> ResourceStatusMapLogSet => Set<ResourceStatusMapLog>();
    public DbSet<FlightStatusMapLog> FlightStatusMapLogSet => Set<FlightStatusMapLog>();
    public DbSet<ArrivalDayOffsetLog> ArrivalDayOffsetLogSet => Set<ArrivalDayOffsetLog>();
    public DbSet<SystemConfigurationLog> SystemConfigurationLogSet => Set<SystemConfigurationLog>();
    public DbSet<TrackingPointLog> TrackingPointLogSet => Set<TrackingPointLog>();
    public DbSet<TrackingPointAliasLog> TrackingPointAliasLogSet => Set<TrackingPointAliasLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("citext");
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddInbox();
        // The user, role and permission audit tables are mapped in the shared project.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BaseAuditConfiguration<>).Assembly);
    }
}

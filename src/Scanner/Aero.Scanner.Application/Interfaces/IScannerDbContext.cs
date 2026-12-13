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
using Aero.Shared.Application.Persistence;
using Aero.Shared.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Aero.Scanner.Application.Interfaces;

/// <summary>The Scanner tenant database as the application layer sees it. Implemented in Infrastructure.</summary>
public interface IScannerDbContext : IDataStoreContext
{
    DatabaseFacade Database { get; }
    ChangeTracker ChangeTracker { get; }
    DbSet<TEntity> Set<TEntity>() where TEntity : class;
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;
    EntityEntry<TEntity> Add<TEntity>(TEntity entity) where TEntity : class;
    EntityEntry<TEntity> Remove<TEntity>(TEntity entity) where TEntity : class;
    void AddRange(IEnumerable<object> entities);
    void RemoveRange(IEnumerable<object> entities);

    /// <summary>Messages received from other services. Written through <see cref="IInboxStore"/>.</summary>
    DbSet<InboxMessage> InboxMessageSet { get; }

    DbSet<ArrivalBag> ArrivalBagSet { get; }
    DbSet<ArrivalBagEvent> ArrivalBagEventSet { get; }
    DbSet<ArrivalFlightReconciliation> ArrivalFlightReconciliationSet { get; }
    DbSet<ArrivalFlightPassenger> ArrivalFlightPassengerSet { get; }
    DbSet<DepartureBag> DepartureBagSet { get; }
    DbSet<DepartureBagEvent> DepartureBagEventSet { get; }
    DbSet<DepartureFlightReconciliation> DepartureFlightReconciliationSet { get; }
    DbSet<DepartureFlightPassenger> DepartureFlightPassengerSet { get; }
    DbSet<DepartureFlight> DepartureFlightSet { get; }
    DbSet<DepartureFlightLog> DepartureFlightLogSet { get; }
    DbSet<ArrivalFlight> ArrivalFlightSet { get; }
    DbSet<ArrivalFlightLog> ArrivalFlightLogSet { get; }
    DbSet<ReconciliationRecord> ReconciliationRecordSet { get; }
    DbSet<Container> ContainerSet { get; }
    DbSet<AirlineHandlingContract> HandlingContractSet { get; }
    DbSet<AirlineHandlingContractFlightNumber> HandlingContractFlightSet { get; }
    DbSet<Company> CompanySet { get; }
    DbSet<ScannerUserProfile> UserProfileSet { get; }
    DbSet<HandheldTerminal> HandheldTerminalSet { get; }
    DbSet<ContainerType> ContainerTypeSet { get; }
    DbSet<ContainerTypeClass> ContainerTypeClassSet { get; }
    DbSet<AirlineClassMap> AirlineClassMapSet { get; }
    DbSet<ResourceStatusMap> ResourceStatusMapSet { get; }
    DbSet<FlightStatusMap> FlightStatusMapSet { get; }
    DbSet<ArrivalDayOffset> ArrivalDayOffsetSet { get; }
    DbSet<SystemConfiguration> SystemConfigurationSet { get; }
    DbSet<AirlineClassMapLog> AirlineClassLogMapSet { get; }
    DbSet<AirlineHandlingContractFlightNumberLog> AirlineHandlingContractFlightNumberLogSet { get; }
    DbSet<AirlineHandlingContractLog> AirlineHandlingContractLogSet { get; }
    DbSet<CompanyLog> CompanyLogSet { get; }
    DbSet<ContainerLog> ContainerLogSet { get; }
    DbSet<ContainerTypeLog> ContainerTypeLogSet { get; }
    DbSet<ContainerTypeClassLog> ContainerTypeClassLogSet { get; }
    DbSet<HandheldTerminalLog> HandheldTerminalLogSet { get; }
    DbSet<ResourceStatusMapLog> ResourceStatusMapLogSet { get; }
    DbSet<FlightStatusMapLog> FlightStatusMapLogSet { get; }
    DbSet<ArrivalDayOffsetLog> ArrivalDayOffsetLogSet { get; }
    DbSet<SystemConfigurationLog> SystemConfigurationLogSet { get; }
    DbSet<TrackingPoint> TrackingPointSet { get; }
    DbSet<TrackingPointAlias> TrackingPointAliasSet { get; }
    DbSet<BagTrackingEvent> BagTrackingEventSet { get; }
    DbSet<TrackingPointLog> TrackingPointLogSet { get; }
    DbSet<TrackingPointAliasLog> TrackingPointAliasLogSet { get; }
}

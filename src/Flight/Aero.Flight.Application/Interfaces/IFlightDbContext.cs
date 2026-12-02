using Aero.Flight.Domain.Audit.MetaData;
using Aero.Flight.Domain.Configuration;
using Aero.Flight.Domain.Messaging;
using Aero.Flight.Domain.Metadatas;
using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Ops.Delays;
using Aero.Flight.Domain.Ops.MovementMessages;
using Aero.Flight.Domain.Ops.Passengers;
using Aero.Flight.Domain.Ops.Resources;
using Aero.Flight.Domain.Ops.Routing;
using Aero.Flight.Domain.Ops.Services;
using Aero.Flight.Domain.Rules;
using Aero.Flight.Domain.Scheduling;
using Aero.Flight.Domain.SeasonalFlightSchedules;
using Aero.Shared.Application.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Aero.Flight.Application.Interfaces;

/// <summary>The tenant's flight database as the application layer sees it. Implemented by the infrastructure DbContext.</summary>
public interface IFlightDbContext : IDataStoreContext
{
    DatabaseFacade Database { get; }
    ChangeTracker ChangeTracker { get; }
    DbSet<TEntity> Set<TEntity>() where TEntity : class;
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;
    EntityEntry<TEntity> Add<TEntity>(TEntity entity) where TEntity : class;
    EntityEntry<TEntity> Remove<TEntity>(TEntity entity) where TEntity : class;
    void AddRange(IEnumerable<object> entities);
    void RemoveRange(IEnumerable<object> entities);

    DbSet<ArrivalFlight> ArrivalFlightSet { get; }
    DbSet<DepartureFlight> DepartureFlightSet { get; }
    DbSet<OpsFlightParkPosition> FlightParkPositionSet { get; }
    DbSet<OpsArrivalGate> OpsArrivalGateSet { get; }
    DbSet<OpsDepartureGate> OpsDepartureGateSet { get; }
    DbSet<OpsArrivalBelt> OpsArrivalBeltSet { get; }
    DbSet<OpsDepartureBelt> OpsDepartureBeltSet { get; }
    DbSet<OpsCounter> OpsDepartureCounterSet { get; }
    DbSet<OpsArrivalCodeShare> OpsArrivalCodeShareSet { get; }
    DbSet<OpsDepartureCodeShare> OpsDepartureCodeShareSet { get; }
    DbSet<OpsArrivalDelay> ArrivalDelaySet { get; }
    DbSet<OpsDepartureDelay> DepartureDelaySet { get; }
    DbSet<OpsArrivalMovementMessage> ArrivalMovementMessageSet { get; }
    DbSet<OpsDepartureMovementMessage> DepartureMovementMessageSet { get; }
    DbSet<OpsArrivalService> ArrivalServiceSet { get; }
    DbSet<OpsDepartureService> DepartureServiceSet { get; }
    DbSet<ArrivalBelt> ArrivalBeltSet { get; }
    DbSet<DepartureBelt> DepartureBeltSet { get; }
    DbSet<OpsArrivalPassenger> ArrivalPassengerSet { get; }
    DbSet<OpsDeparturePassenger> DeparturePassengerSet { get; }
    DbSet<OpsTransferPassenger> TransferPassengerSet { get; }
    DbSet<OpsArrivalRouting> ArrivalRoutingSet { get; }
    DbSet<OpsDepartureRouting> DepartureRoutingSet { get; }
    DbSet<ScheduleSeason> ScheduleSeasonSet { get; }
    DbSet<SeasonalFlightScheduleArrivalFlight> SeasonalFlightScheduleArrivalFlightSet { get; }
    DbSet<SeasonalFlightScheduleDepartureFlight> SeasonalFlightScheduleDepartureFlightSet { get; }
    DbSet<SeasonalFlightScheduleArrivalFlightRouting> SeasonalFlightScheduleArrivalFlightRoutingSet { get; }
    DbSet<SeasonalFlightScheduleDepartureFlightRouting> SeasonalFlightScheduleDepartureFlightRoutingSet { get; }
    DbSet<Airport> AirportSet { get; }
    DbSet<Airline> AirlineSet { get; }
    DbSet<AirlineContact> AirlineContactSet { get; }
    DbSet<AirlineLogo> AirlineLogoSet { get; }
    DbSet<AirportImage> AirportImageSet { get; }
    DbSet<Company> CompanySet { get; }
    DbSet<CompanyType> CompanyTypeSet { get; }
    DbSet<CompanyContact> CompanyContactSet { get; }
    DbSet<CheckinClass> CheckinClassSet { get; }
    DbSet<AircraftType> AircraftTypeSet { get; }
    DbSet<Aircraft> AircraftSet { get; }
    DbSet<Terminal> TerminalSet { get; }
    DbSet<Gate> GateSet { get; }
    DbSet<Counter> CounterSet { get; }
    DbSet<ParkPosition> ParkingPositionSet { get; }
    DbSet<Runway> RunwaySet { get; }
    DbSet<DelayReason> DelayReasonSet { get; }
    DbSet<FlightStatus> FlightStatusSet { get; }
    DbSet<FlightType> FlightTypeSet { get; }
    DbSet<ArrivalBeltStatus> ArrivalBeltStatusSet { get; }
    DbSet<DepartureBeltStatus> DepartureBeltStatusSet { get; }
    DbSet<GateStatus> GateStatusSet { get; }
    DbSet<CounterStatus> CounterStatusSet { get; }
    DbSet<GateType> GateTypeSet { get; }
    DbSet<ParkPositionType> ParkPositionTypeSet { get; }
    DbSet<CountryType> CountryTypeSet { get; }
    DbSet<Country> CountrySet { get; }
    DbSet<DeBoardingStatus> DeBoardingStatusSet { get; }
    DbSet<Region> RegionSet { get; }
    DbSet<HandlingService> HandlingServiceSet { get; }
    DbSet<AircraftSizeCategory> AircraftSizeCategorySet { get; }
    DbSet<Remark> RemarkSet { get; }
    DbSet<AircraftNoiseCategory> AircraftNoiseCategorySet { get; }
    DbSet<Timezone> TimezoneSet { get; }
    DbSet<AircraftAudit> AircraftAuditSet { get; }
    DbSet<AircraftSizeCategoryAudit> AircraftSizeCategoryAuditSet { get; }
    DbSet<AircraftTypeAudit> AircraftTypeAuditSet { get; }
    DbSet<AirlineAudit> AirlineAuditSet { get; }
    DbSet<AirportAudit> AirportAuditSet { get; }
    DbSet<ArrivalBeltAudit> ArrivalBeltAuditSet { get; }
    DbSet<CounterAudit> CounterAuditSet { get; }
    DbSet<CountryAudit> CountryAuditSet { get; }
    DbSet<DelayReasonAudit> DelayReasonAuditSet { get; }
    DbSet<DepartureBeltAudit> DepartureBeltAuditSet { get; }
    DbSet<GateAudit> GateAuditSet { get; }
    DbSet<HandlingServiceAudit> HandlingServiceAuditSet { get; }
    DbSet<RemarkAudit> RemarkAuditSet { get; }
    DbSet<RunwayAudit> RunwayAuditSet { get; }
    DbSet<ParkPositionAudit> ParkPositionAuditSet { get; }
    DbSet<TerminalAudit> TerminalAuditSet { get; }
    DbSet<CompanyAudit> CompanyAuditSet { get; }
    DbSet<CompanyTypeAudit> CompanyTypeAuditSet { get; }
    DbSet<CheckinClassAudit> CheckinClassAuditSet { get; }
    DbSet<SystemProperty> SystemPropertySet { get; }
    DbSet<OutboxMessage> OutboxMessageSet { get; }
    DbSet<InboxMessage> InboxMessageSet { get; }
    DbSet<Rule> RuleSet { get; }
    DbSet<RuleTriggerAssignment> RuleTriggerAssignmentSet { get; }
    DbSet<RuleConditionGroup> RuleConditionGroupSet { get; }
    DbSet<RuleCondition> RuleConditionSet { get; }
    DbSet<RuleAction> RuleActionSet { get; }
    DbSet<RuleActionTypeMetadata> RuleActionTypeMetadataSet { get; }
    DbSet<RuleTriggerMetadata> RuleTriggerMetadataSet { get; }
    DbSet<RuleFieldMetadata> RuleFieldMetadataSet { get; }
    DbSet<RuleFieldTriggerMetadata> RuleFieldTriggerMetadataSet { get; }
    DbSet<RuleFieldActionTypeMetadata> RuleFieldActionTypeMetadataSet { get; }
    DbSet<JobSchedule> JobScheduleSet { get; }
}

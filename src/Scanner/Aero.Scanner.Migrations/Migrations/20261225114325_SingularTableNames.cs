using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261225114325_SingularTableNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AirlineHandlingContractFlightNumbers_AirlineHandlingContrac~",
            schema: "references",
            table: "AirlineHandlingContractFlightNumbers");

        migrationBuilder.DropForeignKey(
            name: "FK_AirlineHandlingContracts_Companies_HandlingCompanyCode",
            schema: "references",
            table: "AirlineHandlingContracts");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalBagEvents_ArrivalBags_BagId",
            schema: "ops",
            table: "ArrivalBagEvents");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalBags_ArrivalFlightPassengers_FlightPassengerId",
            schema: "ops",
            table: "ArrivalBags");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalFlightPassengers_ArrivalFlights_FlightId",
            schema: "ops",
            table: "ArrivalFlightPassengers");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalFlightReconciliations_ArrivalFlights_FlightId",
            schema: "ops",
            table: "ArrivalFlightReconciliations");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalFlights_Companies_HandlingCompanyCode",
            schema: "ops",
            table: "ArrivalFlights");

        migrationBuilder.DropForeignKey(
            name: "FK_BagTrackingEvents_TrackingPoints_TrackingPointId",
            schema: "ops",
            table: "BagTrackingEvents");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureBagEvents_DepartureBags_BagId",
            schema: "ops",
            table: "DepartureBagEvents");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureBags_DepartureFlightPassengers_FlightPassengerId",
            schema: "ops",
            table: "DepartureBags");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlightPassengers_DepartureFlights_FlightId",
            schema: "ops",
            table: "DepartureFlightPassengers");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlightReconciliations_DepartureFlights_FlightId",
            schema: "ops",
            table: "DepartureFlightReconciliations");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlights_Companies_HandlingCompanyCode",
            schema: "ops",
            table: "DepartureFlights");

        migrationBuilder.DropForeignKey(
            name: "FK_Hhts_Companies_AssignedCompanyCode",
            schema: "references",
            table: "Hhts");

        migrationBuilder.DropForeignKey(
            name: "FK_TrackingPointAliases_TrackingPoints_TrackingPointId",
            schema: "ops",
            table: "TrackingPointAliases");

        migrationBuilder.DropForeignKey(
            name: "FK_UserProfiles_Companies_CompanyCode",
            schema: "references",
            table: "UserProfiles");

        migrationBuilder.DropForeignKey(
            name: "FK_UserProfiles_User_UserId",
            schema: "references",
            table: "UserProfiles");

        migrationBuilder.DropPrimaryKey(
            name: "PK_UserProfiles",
            schema: "references",
            table: "UserProfiles");

        migrationBuilder.DropPrimaryKey(
            name: "PK_TrackingPoints",
            schema: "ops",
            table: "TrackingPoints");

        migrationBuilder.DropPrimaryKey(
            name: "PK_TrackingPointAliases",
            schema: "ops",
            table: "TrackingPointAliases");

        migrationBuilder.DropPrimaryKey(
            name: "PK_SystemConfigurations",
            schema: "references",
            table: "SystemConfigurations");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ResourceMaps",
            schema: "references",
            table: "ResourceMaps");

        migrationBuilder.DropPrimaryKey(
            name: "PK_InboxMessages",
            schema: "messaging",
            table: "InboxMessages");

        migrationBuilder.DropPrimaryKey(
            name: "PK_Hhts",
            schema: "references",
            table: "Hhts");

        migrationBuilder.DropPrimaryKey(
            name: "PK_FlightStatusMaps",
            schema: "references",
            table: "FlightStatusMaps");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureFlights",
            schema: "ops",
            table: "DepartureFlights");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureFlightReconciliations",
            schema: "ops",
            table: "DepartureFlightReconciliations");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureFlightPassengers",
            schema: "ops",
            table: "DepartureFlightPassengers");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureFlightContainers",
            schema: "ops",
            table: "DepartureFlightContainers");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureBags",
            schema: "ops",
            table: "DepartureBags");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureBagEvents",
            schema: "ops",
            table: "DepartureBagEvents");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ContainerTypes",
            schema: "references",
            table: "ContainerTypes");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ContainerTypeClasses",
            schema: "references",
            table: "ContainerTypeClasses");

        migrationBuilder.DropPrimaryKey(
            name: "PK_Companies",
            schema: "references",
            table: "Companies");

        migrationBuilder.DropPrimaryKey(
            name: "PK_BagTrackingEvents",
            schema: "ops",
            table: "BagTrackingEvents");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalFlights",
            schema: "ops",
            table: "ArrivalFlights");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalFlightReconciliations",
            schema: "ops",
            table: "ArrivalFlightReconciliations");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalFlightPassengers",
            schema: "ops",
            table: "ArrivalFlightPassengers");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalDayOffsets",
            schema: "references",
            table: "ArrivalDayOffsets");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalBags",
            schema: "ops",
            table: "ArrivalBags");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalBagEvents",
            schema: "ops",
            table: "ArrivalBagEvents");

        migrationBuilder.DropPrimaryKey(
            name: "PK_AirlineHandlingContracts",
            schema: "references",
            table: "AirlineHandlingContracts");

        migrationBuilder.DropPrimaryKey(
            name: "PK_AirlineHandlingContractFlightNumbers",
            schema: "references",
            table: "AirlineHandlingContractFlightNumbers");

        migrationBuilder.RenameTable(
            name: "UserProfiles",
            schema: "references",
            newName: "UserProfile",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "TrackingPoints",
            schema: "ops",
            newName: "TrackingPoint",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "TrackingPointAliases",
            schema: "ops",
            newName: "TrackingPointAlias",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "SystemConfigurations",
            schema: "references",
            newName: "SystemConfiguration",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "ResourceMaps",
            schema: "references",
            newName: "ResourceMap",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "InboxMessages",
            schema: "messaging",
            newName: "InboxMessage",
            newSchema: "messaging");

        migrationBuilder.RenameTable(
            name: "Hhts",
            schema: "references",
            newName: "Hht",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "FlightStatusMaps",
            schema: "references",
            newName: "FlightStatusMap",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "DepartureFlights",
            schema: "ops",
            newName: "DepartureFlight",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightReconciliations",
            schema: "ops",
            newName: "DepartureFlightReconciliation",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightPassengers",
            schema: "ops",
            newName: "DepartureFlightPassenger",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightContainers",
            schema: "ops",
            newName: "DepartureFlightContainer",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureBags",
            schema: "ops",
            newName: "DepartureBag",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureBagEvents",
            schema: "ops",
            newName: "DepartureBagEvent",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ContainerTypes",
            schema: "references",
            newName: "ContainerType",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "ContainerTypeClasses",
            schema: "references",
            newName: "ContainerTypeClass",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "Companies",
            schema: "references",
            newName: "Company",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "BagTrackingEvents",
            schema: "ops",
            newName: "BagTrackingEvent",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlights",
            schema: "ops",
            newName: "ArrivalFlight",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlightReconciliations",
            schema: "ops",
            newName: "ArrivalFlightReconciliation",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlightPassengers",
            schema: "ops",
            newName: "ArrivalFlightPassenger",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalDayOffsets",
            schema: "references",
            newName: "ArrivalDayOffset",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "ArrivalBags",
            schema: "ops",
            newName: "ArrivalBag",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalBagEvents",
            schema: "ops",
            newName: "ArrivalBagEvent",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "AirlineHandlingContracts",
            schema: "references",
            newName: "AirlineHandlingContract",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "AirlineHandlingContractFlightNumbers",
            schema: "references",
            newName: "AirlineHandlingContractFlightNumber",
            newSchema: "references");

        migrationBuilder.RenameIndex(
            name: "IX_UserProfiles_CompanyCode",
            schema: "references",
            table: "UserProfile",
            newName: "IX_UserProfile_CompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_TrackingPoints_AirportCode_Code",
            schema: "ops",
            table: "TrackingPoint",
            newName: "IX_TrackingPoint_AirportCode_Code");

        migrationBuilder.RenameIndex(
            name: "IX_TrackingPointAliases_TrackingPointId",
            schema: "ops",
            table: "TrackingPointAlias",
            newName: "IX_TrackingPointAlias_TrackingPointId");

        migrationBuilder.RenameIndex(
            name: "IX_TrackingPointAliases_Code",
            schema: "ops",
            table: "TrackingPointAlias",
            newName: "IX_TrackingPointAlias_Code");

        migrationBuilder.RenameIndex(
            name: "IX_InboxMessages_WaitingFor",
            schema: "messaging",
            table: "InboxMessage",
            newName: "IX_InboxMessage_WaitingFor");

        migrationBuilder.RenameIndex(
            name: "IX_InboxMessages_Source_MessageId",
            schema: "messaging",
            table: "InboxMessage",
            newName: "IX_InboxMessage_Source_MessageId");

        migrationBuilder.RenameIndex(
            name: "IX_Hhts_DeviceId",
            schema: "references",
            table: "Hht",
            newName: "IX_Hht_DeviceId");

        migrationBuilder.RenameIndex(
            name: "IX_Hhts_AssignedCompanyCode",
            schema: "references",
            table: "Hht",
            newName: "IX_Hht_AssignedCompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlights_ScheduledDateTime_HandlingCompanyCode_Flig~",
            schema: "ops",
            table: "DepartureFlight",
            newName: "IX_DepartureFlight_ScheduledDateTime_HandlingCompanyCode_Fligh~");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlights_RemoteSystemId",
            schema: "ops",
            table: "DepartureFlight",
            newName: "IX_DepartureFlight_RemoteSystemId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlights_HandlingCompanyCode",
            schema: "ops",
            table: "DepartureFlight",
            newName: "IX_DepartureFlight_HandlingCompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlights_AirlineCode_FlightNumber_FlightLocalDate",
            schema: "ops",
            table: "DepartureFlight",
            newName: "IX_DepartureFlight_AirlineCode_FlightNumber_FlightLocalDate");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlights_AirlineCode_FlightNumber_FlightIataDate",
            schema: "ops",
            table: "DepartureFlight",
            newName: "IX_DepartureFlight_AirlineCode_FlightNumber_FlightIataDate");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightReconciliations_FlightId",
            schema: "ops",
            table: "DepartureFlightReconciliation",
            newName: "IX_DepartureFlightReconciliation_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightPassengers_FlightId_SequenceNumber",
            schema: "ops",
            table: "DepartureFlightPassenger",
            newName: "IX_DepartureFlightPassenger_FlightId_SequenceNumber");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightPassengers_FlightId_SecurityNumber",
            schema: "ops",
            table: "DepartureFlightPassenger",
            newName: "IX_DepartureFlightPassenger_FlightId_SecurityNumber");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightPassengers_FlightId",
            schema: "ops",
            table: "DepartureFlightPassenger",
            newName: "IX_DepartureFlightPassenger_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightContainers_FlightId",
            schema: "ops",
            table: "DepartureFlightContainer",
            newName: "IX_DepartureFlightContainer_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureBags_FlightPassengerId_TagNumber",
            schema: "ops",
            table: "DepartureBag",
            newName: "IX_DepartureBag_FlightPassengerId_TagNumber");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureBagEvents_BagId",
            schema: "ops",
            table: "DepartureBagEvent",
            newName: "IX_DepartureBagEvent_BagId");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvents_TrackingPointId",
            schema: "ops",
            table: "BagTrackingEvent",
            newName: "IX_BagTrackingEvent_TrackingPointId");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvents_TagNumber",
            schema: "ops",
            table: "BagTrackingEvent",
            newName: "IX_BagTrackingEvent_TagNumber");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvents_Source_SourceKey",
            schema: "ops",
            table: "BagTrackingEvent",
            newName: "IX_BagTrackingEvent_Source_SourceKey");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvents_HandlingCompanyCode_FlightDate",
            schema: "ops",
            table: "BagTrackingEvent",
            newName: "IX_BagTrackingEvent_HandlingCompanyCode_FlightDate");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvents_EventUid",
            schema: "ops",
            table: "BagTrackingEvent",
            newName: "IX_BagTrackingEvent_EventUid");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvents_AirlineCode_FlightDate",
            schema: "ops",
            table: "BagTrackingEvent",
            newName: "IX_BagTrackingEvent_AirlineCode_FlightDate");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlights_ScheduledDateTime_HandlingCompanyCode_Flight~",
            schema: "ops",
            table: "ArrivalFlight",
            newName: "IX_ArrivalFlight_ScheduledDateTime_HandlingCompanyCode_FlightS~");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlights_RemoteSystemId",
            schema: "ops",
            table: "ArrivalFlight",
            newName: "IX_ArrivalFlight_RemoteSystemId");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlights_HandlingCompanyCode",
            schema: "ops",
            table: "ArrivalFlight",
            newName: "IX_ArrivalFlight_HandlingCompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlights_AirlineCode_FlightNumber_FlightLocalDate",
            schema: "ops",
            table: "ArrivalFlight",
            newName: "IX_ArrivalFlight_AirlineCode_FlightNumber_FlightLocalDate");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlights_AirlineCode_FlightNumber_FlightIataDate",
            schema: "ops",
            table: "ArrivalFlight",
            newName: "IX_ArrivalFlight_AirlineCode_FlightNumber_FlightIataDate");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlightReconciliations_FlightId",
            schema: "ops",
            table: "ArrivalFlightReconciliation",
            newName: "IX_ArrivalFlightReconciliation_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlightPassengers_FlightId_SequenceNumber",
            schema: "ops",
            table: "ArrivalFlightPassenger",
            newName: "IX_ArrivalFlightPassenger_FlightId_SequenceNumber");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlightPassengers_FlightId_SecurityNumber",
            schema: "ops",
            table: "ArrivalFlightPassenger",
            newName: "IX_ArrivalFlightPassenger_FlightId_SecurityNumber");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlightPassengers_FlightId",
            schema: "ops",
            table: "ArrivalFlightPassenger",
            newName: "IX_ArrivalFlightPassenger_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalBags_TagNumber",
            schema: "ops",
            table: "ArrivalBag",
            newName: "IX_ArrivalBag_TagNumber");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalBags_FlightPassengerId",
            schema: "ops",
            table: "ArrivalBag",
            newName: "IX_ArrivalBag_FlightPassengerId");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalBagEvents_BagId",
            schema: "ops",
            table: "ArrivalBagEvent",
            newName: "IX_ArrivalBagEvent_BagId");

        migrationBuilder.RenameIndex(
            name: "IX_AirlineHandlingContracts_ValidFrom_ValidTo",
            schema: "references",
            table: "AirlineHandlingContract",
            newName: "IX_AirlineHandlingContract_ValidFrom_ValidTo");

        migrationBuilder.RenameIndex(
            name: "IX_AirlineHandlingContracts_HandlingCompanyCode",
            schema: "references",
            table: "AirlineHandlingContract",
            newName: "IX_AirlineHandlingContract_HandlingCompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_AirlineHandlingContracts_AirlineCode_IsActive",
            schema: "references",
            table: "AirlineHandlingContract",
            newName: "IX_AirlineHandlingContract_AirlineCode_IsActive");

        migrationBuilder.RenameIndex(
            name: "IX_AirlineHandlingContractFlightNumbers_ContractId_FlightNumber",
            schema: "references",
            table: "AirlineHandlingContractFlightNumber",
            newName: "IX_AirlineHandlingContractFlightNumber_ContractId_FlightNumber");

        migrationBuilder.AddPrimaryKey(
            name: "PK_UserProfile",
            schema: "references",
            table: "UserProfile",
            column: "UserId");

        migrationBuilder.AddPrimaryKey(
            name: "PK_TrackingPoint",
            schema: "ops",
            table: "TrackingPoint",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_TrackingPointAlias",
            schema: "ops",
            table: "TrackingPointAlias",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_SystemConfiguration",
            schema: "references",
            table: "SystemConfiguration",
            column: "Key");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ResourceMap",
            schema: "references",
            table: "ResourceMap",
            columns: new[] { "SourceResourceName", "SourceResourceStatus" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_InboxMessage",
            schema: "messaging",
            table: "InboxMessage",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_Hht",
            schema: "references",
            table: "Hht",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_FlightStatusMap",
            schema: "references",
            table: "FlightStatusMap",
            columns: new[] { "Direction", "SourceStatus" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureFlight",
            schema: "ops",
            table: "DepartureFlight",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureFlightReconciliation",
            schema: "ops",
            table: "DepartureFlightReconciliation",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureFlightPassenger",
            schema: "ops",
            table: "DepartureFlightPassenger",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureFlightContainer",
            schema: "ops",
            table: "DepartureFlightContainer",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureBag",
            schema: "ops",
            table: "DepartureBag",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureBagEvent",
            schema: "ops",
            table: "DepartureBagEvent",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ContainerType",
            schema: "references",
            table: "ContainerType",
            column: "Code");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ContainerTypeClass",
            schema: "references",
            table: "ContainerTypeClass",
            columns: new[] { "TypeCode", "ClassCode" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_Company",
            schema: "references",
            table: "Company",
            column: "Code");

        migrationBuilder.AddPrimaryKey(
            name: "PK_BagTrackingEvent",
            schema: "ops",
            table: "BagTrackingEvent",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalFlight",
            schema: "ops",
            table: "ArrivalFlight",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalFlightReconciliation",
            schema: "ops",
            table: "ArrivalFlightReconciliation",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalFlightPassenger",
            schema: "ops",
            table: "ArrivalFlightPassenger",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalDayOffset",
            schema: "references",
            table: "ArrivalDayOffset",
            columns: new[] { "AirlineCode", "FlightNumber" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalBag",
            schema: "ops",
            table: "ArrivalBag",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalBagEvent",
            schema: "ops",
            table: "ArrivalBagEvent",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_AirlineHandlingContract",
            schema: "references",
            table: "AirlineHandlingContract",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_AirlineHandlingContractFlightNumber",
            schema: "references",
            table: "AirlineHandlingContractFlightNumber",
            column: "Id");

        migrationBuilder.AddForeignKey(
            name: "FK_AirlineHandlingContract_Company_HandlingCompanyCode",
            schema: "references",
            table: "AirlineHandlingContract",
            column: "HandlingCompanyCode",
            principalSchema: "references",
            principalTable: "Company",
            principalColumn: "Code",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_AirlineHandlingContractFlightNumber_AirlineHandlingContract~",
            schema: "references",
            table: "AirlineHandlingContractFlightNumber",
            column: "ContractId",
            principalSchema: "references",
            principalTable: "AirlineHandlingContract",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalBag_ArrivalFlightPassenger_FlightPassengerId",
            schema: "ops",
            table: "ArrivalBag",
            column: "FlightPassengerId",
            principalSchema: "ops",
            principalTable: "ArrivalFlightPassenger",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalBagEvent_ArrivalBag_BagId",
            schema: "ops",
            table: "ArrivalBagEvent",
            column: "BagId",
            principalSchema: "ops",
            principalTable: "ArrivalBag",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalFlight_Company_HandlingCompanyCode",
            schema: "ops",
            table: "ArrivalFlight",
            column: "HandlingCompanyCode",
            principalSchema: "references",
            principalTable: "Company",
            principalColumn: "Code",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalFlightPassenger_ArrivalFlight_FlightId",
            schema: "ops",
            table: "ArrivalFlightPassenger",
            column: "FlightId",
            principalSchema: "ops",
            principalTable: "ArrivalFlight",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalFlightReconciliation_ArrivalFlight_FlightId",
            schema: "ops",
            table: "ArrivalFlightReconciliation",
            column: "FlightId",
            principalSchema: "ops",
            principalTable: "ArrivalFlight",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_BagTrackingEvent_TrackingPoint_TrackingPointId",
            schema: "ops",
            table: "BagTrackingEvent",
            column: "TrackingPointId",
            principalSchema: "ops",
            principalTable: "TrackingPoint",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureBag_DepartureFlightPassenger_FlightPassengerId",
            schema: "ops",
            table: "DepartureBag",
            column: "FlightPassengerId",
            principalSchema: "ops",
            principalTable: "DepartureFlightPassenger",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureBagEvent_DepartureBag_BagId",
            schema: "ops",
            table: "DepartureBagEvent",
            column: "BagId",
            principalSchema: "ops",
            principalTable: "DepartureBag",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlight_Company_HandlingCompanyCode",
            schema: "ops",
            table: "DepartureFlight",
            column: "HandlingCompanyCode",
            principalSchema: "references",
            principalTable: "Company",
            principalColumn: "Code",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlightPassenger_DepartureFlight_FlightId",
            schema: "ops",
            table: "DepartureFlightPassenger",
            column: "FlightId",
            principalSchema: "ops",
            principalTable: "DepartureFlight",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlightReconciliation_DepartureFlight_FlightId",
            schema: "ops",
            table: "DepartureFlightReconciliation",
            column: "FlightId",
            principalSchema: "ops",
            principalTable: "DepartureFlight",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Hht_Company_AssignedCompanyCode",
            schema: "references",
            table: "Hht",
            column: "AssignedCompanyCode",
            principalSchema: "references",
            principalTable: "Company",
            principalColumn: "Code",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_TrackingPointAlias_TrackingPoint_TrackingPointId",
            schema: "ops",
            table: "TrackingPointAlias",
            column: "TrackingPointId",
            principalSchema: "ops",
            principalTable: "TrackingPoint",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_UserProfile_Company_CompanyCode",
            schema: "references",
            table: "UserProfile",
            column: "CompanyCode",
            principalSchema: "references",
            principalTable: "Company",
            principalColumn: "Code",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_UserProfile_User_UserId",
            schema: "references",
            table: "UserProfile",
            column: "UserId",
            principalSchema: "identity",
            principalTable: "User",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_AirlineHandlingContract_Company_HandlingCompanyCode",
            schema: "references",
            table: "AirlineHandlingContract");

        migrationBuilder.DropForeignKey(
            name: "FK_AirlineHandlingContractFlightNumber_AirlineHandlingContract~",
            schema: "references",
            table: "AirlineHandlingContractFlightNumber");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalBag_ArrivalFlightPassenger_FlightPassengerId",
            schema: "ops",
            table: "ArrivalBag");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalBagEvent_ArrivalBag_BagId",
            schema: "ops",
            table: "ArrivalBagEvent");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalFlight_Company_HandlingCompanyCode",
            schema: "ops",
            table: "ArrivalFlight");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalFlightPassenger_ArrivalFlight_FlightId",
            schema: "ops",
            table: "ArrivalFlightPassenger");

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalFlightReconciliation_ArrivalFlight_FlightId",
            schema: "ops",
            table: "ArrivalFlightReconciliation");

        migrationBuilder.DropForeignKey(
            name: "FK_BagTrackingEvent_TrackingPoint_TrackingPointId",
            schema: "ops",
            table: "BagTrackingEvent");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureBag_DepartureFlightPassenger_FlightPassengerId",
            schema: "ops",
            table: "DepartureBag");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureBagEvent_DepartureBag_BagId",
            schema: "ops",
            table: "DepartureBagEvent");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlight_Company_HandlingCompanyCode",
            schema: "ops",
            table: "DepartureFlight");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlightPassenger_DepartureFlight_FlightId",
            schema: "ops",
            table: "DepartureFlightPassenger");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlightReconciliation_DepartureFlight_FlightId",
            schema: "ops",
            table: "DepartureFlightReconciliation");

        migrationBuilder.DropForeignKey(
            name: "FK_Hht_Company_AssignedCompanyCode",
            schema: "references",
            table: "Hht");

        migrationBuilder.DropForeignKey(
            name: "FK_TrackingPointAlias_TrackingPoint_TrackingPointId",
            schema: "ops",
            table: "TrackingPointAlias");

        migrationBuilder.DropForeignKey(
            name: "FK_UserProfile_Company_CompanyCode",
            schema: "references",
            table: "UserProfile");

        migrationBuilder.DropForeignKey(
            name: "FK_UserProfile_User_UserId",
            schema: "references",
            table: "UserProfile");

        migrationBuilder.DropPrimaryKey(
            name: "PK_UserProfile",
            schema: "references",
            table: "UserProfile");

        migrationBuilder.DropPrimaryKey(
            name: "PK_TrackingPointAlias",
            schema: "ops",
            table: "TrackingPointAlias");

        migrationBuilder.DropPrimaryKey(
            name: "PK_TrackingPoint",
            schema: "ops",
            table: "TrackingPoint");

        migrationBuilder.DropPrimaryKey(
            name: "PK_SystemConfiguration",
            schema: "references",
            table: "SystemConfiguration");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ResourceMap",
            schema: "references",
            table: "ResourceMap");

        migrationBuilder.DropPrimaryKey(
            name: "PK_InboxMessage",
            schema: "messaging",
            table: "InboxMessage");

        migrationBuilder.DropPrimaryKey(
            name: "PK_Hht",
            schema: "references",
            table: "Hht");

        migrationBuilder.DropPrimaryKey(
            name: "PK_FlightStatusMap",
            schema: "references",
            table: "FlightStatusMap");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureFlightReconciliation",
            schema: "ops",
            table: "DepartureFlightReconciliation");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureFlightPassenger",
            schema: "ops",
            table: "DepartureFlightPassenger");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureFlightContainer",
            schema: "ops",
            table: "DepartureFlightContainer");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureFlight",
            schema: "ops",
            table: "DepartureFlight");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureBagEvent",
            schema: "ops",
            table: "DepartureBagEvent");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DepartureBag",
            schema: "ops",
            table: "DepartureBag");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ContainerTypeClass",
            schema: "references",
            table: "ContainerTypeClass");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ContainerType",
            schema: "references",
            table: "ContainerType");

        migrationBuilder.DropPrimaryKey(
            name: "PK_Company",
            schema: "references",
            table: "Company");

        migrationBuilder.DropPrimaryKey(
            name: "PK_BagTrackingEvent",
            schema: "ops",
            table: "BagTrackingEvent");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalFlightReconciliation",
            schema: "ops",
            table: "ArrivalFlightReconciliation");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalFlightPassenger",
            schema: "ops",
            table: "ArrivalFlightPassenger");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalFlight",
            schema: "ops",
            table: "ArrivalFlight");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalDayOffset",
            schema: "references",
            table: "ArrivalDayOffset");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalBagEvent",
            schema: "ops",
            table: "ArrivalBagEvent");

        migrationBuilder.DropPrimaryKey(
            name: "PK_ArrivalBag",
            schema: "ops",
            table: "ArrivalBag");

        migrationBuilder.DropPrimaryKey(
            name: "PK_AirlineHandlingContractFlightNumber",
            schema: "references",
            table: "AirlineHandlingContractFlightNumber");

        migrationBuilder.DropPrimaryKey(
            name: "PK_AirlineHandlingContract",
            schema: "references",
            table: "AirlineHandlingContract");

        migrationBuilder.RenameTable(
            name: "UserProfile",
            schema: "references",
            newName: "UserProfiles",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "TrackingPointAlias",
            schema: "ops",
            newName: "TrackingPointAliases",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "TrackingPoint",
            schema: "ops",
            newName: "TrackingPoints",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "SystemConfiguration",
            schema: "references",
            newName: "SystemConfigurations",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "ResourceMap",
            schema: "references",
            newName: "ResourceMaps",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "InboxMessage",
            schema: "messaging",
            newName: "InboxMessages",
            newSchema: "messaging");

        migrationBuilder.RenameTable(
            name: "Hht",
            schema: "references",
            newName: "Hhts",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "FlightStatusMap",
            schema: "references",
            newName: "FlightStatusMaps",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "DepartureFlightReconciliation",
            schema: "ops",
            newName: "DepartureFlightReconciliations",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightPassenger",
            schema: "ops",
            newName: "DepartureFlightPassengers",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlightContainer",
            schema: "ops",
            newName: "DepartureFlightContainers",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureFlight",
            schema: "ops",
            newName: "DepartureFlights",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureBagEvent",
            schema: "ops",
            newName: "DepartureBagEvents",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "DepartureBag",
            schema: "ops",
            newName: "DepartureBags",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ContainerTypeClass",
            schema: "references",
            newName: "ContainerTypeClasses",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "ContainerType",
            schema: "references",
            newName: "ContainerTypes",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "Company",
            schema: "references",
            newName: "Companies",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "BagTrackingEvent",
            schema: "ops",
            newName: "BagTrackingEvents",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlightReconciliation",
            schema: "ops",
            newName: "ArrivalFlightReconciliations",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlightPassenger",
            schema: "ops",
            newName: "ArrivalFlightPassengers",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalFlight",
            schema: "ops",
            newName: "ArrivalFlights",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalDayOffset",
            schema: "references",
            newName: "ArrivalDayOffsets",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "ArrivalBagEvent",
            schema: "ops",
            newName: "ArrivalBagEvents",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "ArrivalBag",
            schema: "ops",
            newName: "ArrivalBags",
            newSchema: "ops");

        migrationBuilder.RenameTable(
            name: "AirlineHandlingContractFlightNumber",
            schema: "references",
            newName: "AirlineHandlingContractFlightNumbers",
            newSchema: "references");

        migrationBuilder.RenameTable(
            name: "AirlineHandlingContract",
            schema: "references",
            newName: "AirlineHandlingContracts",
            newSchema: "references");

        migrationBuilder.RenameIndex(
            name: "IX_UserProfile_CompanyCode",
            schema: "references",
            table: "UserProfiles",
            newName: "IX_UserProfiles_CompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_TrackingPointAlias_TrackingPointId",
            schema: "ops",
            table: "TrackingPointAliases",
            newName: "IX_TrackingPointAliases_TrackingPointId");

        migrationBuilder.RenameIndex(
            name: "IX_TrackingPointAlias_Code",
            schema: "ops",
            table: "TrackingPointAliases",
            newName: "IX_TrackingPointAliases_Code");

        migrationBuilder.RenameIndex(
            name: "IX_TrackingPoint_AirportCode_Code",
            schema: "ops",
            table: "TrackingPoints",
            newName: "IX_TrackingPoints_AirportCode_Code");

        migrationBuilder.RenameIndex(
            name: "IX_InboxMessage_WaitingFor",
            schema: "messaging",
            table: "InboxMessages",
            newName: "IX_InboxMessages_WaitingFor");

        migrationBuilder.RenameIndex(
            name: "IX_InboxMessage_Source_MessageId",
            schema: "messaging",
            table: "InboxMessages",
            newName: "IX_InboxMessages_Source_MessageId");

        migrationBuilder.RenameIndex(
            name: "IX_Hht_DeviceId",
            schema: "references",
            table: "Hhts",
            newName: "IX_Hhts_DeviceId");

        migrationBuilder.RenameIndex(
            name: "IX_Hht_AssignedCompanyCode",
            schema: "references",
            table: "Hhts",
            newName: "IX_Hhts_AssignedCompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightReconciliation_FlightId",
            schema: "ops",
            table: "DepartureFlightReconciliations",
            newName: "IX_DepartureFlightReconciliations_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightPassenger_FlightId_SequenceNumber",
            schema: "ops",
            table: "DepartureFlightPassengers",
            newName: "IX_DepartureFlightPassengers_FlightId_SequenceNumber");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightPassenger_FlightId_SecurityNumber",
            schema: "ops",
            table: "DepartureFlightPassengers",
            newName: "IX_DepartureFlightPassengers_FlightId_SecurityNumber");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightPassenger_FlightId",
            schema: "ops",
            table: "DepartureFlightPassengers",
            newName: "IX_DepartureFlightPassengers_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlightContainer_FlightId",
            schema: "ops",
            table: "DepartureFlightContainers",
            newName: "IX_DepartureFlightContainers_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlight_ScheduledDateTime_HandlingCompanyCode_Fligh~",
            schema: "ops",
            table: "DepartureFlights",
            newName: "IX_DepartureFlights_ScheduledDateTime_HandlingCompanyCode_Flig~");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlight_RemoteSystemId",
            schema: "ops",
            table: "DepartureFlights",
            newName: "IX_DepartureFlights_RemoteSystemId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlight_HandlingCompanyCode",
            schema: "ops",
            table: "DepartureFlights",
            newName: "IX_DepartureFlights_HandlingCompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlight_AirlineCode_FlightNumber_FlightLocalDate",
            schema: "ops",
            table: "DepartureFlights",
            newName: "IX_DepartureFlights_AirlineCode_FlightNumber_FlightLocalDate");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureFlight_AirlineCode_FlightNumber_FlightIataDate",
            schema: "ops",
            table: "DepartureFlights",
            newName: "IX_DepartureFlights_AirlineCode_FlightNumber_FlightIataDate");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureBagEvent_BagId",
            schema: "ops",
            table: "DepartureBagEvents",
            newName: "IX_DepartureBagEvents_BagId");

        migrationBuilder.RenameIndex(
            name: "IX_DepartureBag_FlightPassengerId_TagNumber",
            schema: "ops",
            table: "DepartureBags",
            newName: "IX_DepartureBags_FlightPassengerId_TagNumber");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvent_TrackingPointId",
            schema: "ops",
            table: "BagTrackingEvents",
            newName: "IX_BagTrackingEvents_TrackingPointId");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvent_TagNumber",
            schema: "ops",
            table: "BagTrackingEvents",
            newName: "IX_BagTrackingEvents_TagNumber");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvent_Source_SourceKey",
            schema: "ops",
            table: "BagTrackingEvents",
            newName: "IX_BagTrackingEvents_Source_SourceKey");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvent_HandlingCompanyCode_FlightDate",
            schema: "ops",
            table: "BagTrackingEvents",
            newName: "IX_BagTrackingEvents_HandlingCompanyCode_FlightDate");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvent_EventUid",
            schema: "ops",
            table: "BagTrackingEvents",
            newName: "IX_BagTrackingEvents_EventUid");

        migrationBuilder.RenameIndex(
            name: "IX_BagTrackingEvent_AirlineCode_FlightDate",
            schema: "ops",
            table: "BagTrackingEvents",
            newName: "IX_BagTrackingEvents_AirlineCode_FlightDate");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlightReconciliation_FlightId",
            schema: "ops",
            table: "ArrivalFlightReconciliations",
            newName: "IX_ArrivalFlightReconciliations_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlightPassenger_FlightId_SequenceNumber",
            schema: "ops",
            table: "ArrivalFlightPassengers",
            newName: "IX_ArrivalFlightPassengers_FlightId_SequenceNumber");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlightPassenger_FlightId_SecurityNumber",
            schema: "ops",
            table: "ArrivalFlightPassengers",
            newName: "IX_ArrivalFlightPassengers_FlightId_SecurityNumber");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlightPassenger_FlightId",
            schema: "ops",
            table: "ArrivalFlightPassengers",
            newName: "IX_ArrivalFlightPassengers_FlightId");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlight_ScheduledDateTime_HandlingCompanyCode_FlightS~",
            schema: "ops",
            table: "ArrivalFlights",
            newName: "IX_ArrivalFlights_ScheduledDateTime_HandlingCompanyCode_Flight~");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlight_RemoteSystemId",
            schema: "ops",
            table: "ArrivalFlights",
            newName: "IX_ArrivalFlights_RemoteSystemId");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlight_HandlingCompanyCode",
            schema: "ops",
            table: "ArrivalFlights",
            newName: "IX_ArrivalFlights_HandlingCompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlight_AirlineCode_FlightNumber_FlightLocalDate",
            schema: "ops",
            table: "ArrivalFlights",
            newName: "IX_ArrivalFlights_AirlineCode_FlightNumber_FlightLocalDate");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalFlight_AirlineCode_FlightNumber_FlightIataDate",
            schema: "ops",
            table: "ArrivalFlights",
            newName: "IX_ArrivalFlights_AirlineCode_FlightNumber_FlightIataDate");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalBagEvent_BagId",
            schema: "ops",
            table: "ArrivalBagEvents",
            newName: "IX_ArrivalBagEvents_BagId");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalBag_TagNumber",
            schema: "ops",
            table: "ArrivalBags",
            newName: "IX_ArrivalBags_TagNumber");

        migrationBuilder.RenameIndex(
            name: "IX_ArrivalBag_FlightPassengerId",
            schema: "ops",
            table: "ArrivalBags",
            newName: "IX_ArrivalBags_FlightPassengerId");

        migrationBuilder.RenameIndex(
            name: "IX_AirlineHandlingContractFlightNumber_ContractId_FlightNumber",
            schema: "references",
            table: "AirlineHandlingContractFlightNumbers",
            newName: "IX_AirlineHandlingContractFlightNumbers_ContractId_FlightNumber");

        migrationBuilder.RenameIndex(
            name: "IX_AirlineHandlingContract_ValidFrom_ValidTo",
            schema: "references",
            table: "AirlineHandlingContracts",
            newName: "IX_AirlineHandlingContracts_ValidFrom_ValidTo");

        migrationBuilder.RenameIndex(
            name: "IX_AirlineHandlingContract_HandlingCompanyCode",
            schema: "references",
            table: "AirlineHandlingContracts",
            newName: "IX_AirlineHandlingContracts_HandlingCompanyCode");

        migrationBuilder.RenameIndex(
            name: "IX_AirlineHandlingContract_AirlineCode_IsActive",
            schema: "references",
            table: "AirlineHandlingContracts",
            newName: "IX_AirlineHandlingContracts_AirlineCode_IsActive");

        migrationBuilder.AddPrimaryKey(
            name: "PK_UserProfiles",
            schema: "references",
            table: "UserProfiles",
            column: "UserId");

        migrationBuilder.AddPrimaryKey(
            name: "PK_TrackingPointAliases",
            schema: "ops",
            table: "TrackingPointAliases",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_TrackingPoints",
            schema: "ops",
            table: "TrackingPoints",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_SystemConfigurations",
            schema: "references",
            table: "SystemConfigurations",
            column: "Key");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ResourceMaps",
            schema: "references",
            table: "ResourceMaps",
            columns: new[] { "SourceResourceName", "SourceResourceStatus" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_InboxMessages",
            schema: "messaging",
            table: "InboxMessages",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_Hhts",
            schema: "references",
            table: "Hhts",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_FlightStatusMaps",
            schema: "references",
            table: "FlightStatusMaps",
            columns: new[] { "Direction", "SourceStatus" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureFlightReconciliations",
            schema: "ops",
            table: "DepartureFlightReconciliations",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureFlightPassengers",
            schema: "ops",
            table: "DepartureFlightPassengers",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureFlightContainers",
            schema: "ops",
            table: "DepartureFlightContainers",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureFlights",
            schema: "ops",
            table: "DepartureFlights",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureBagEvents",
            schema: "ops",
            table: "DepartureBagEvents",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DepartureBags",
            schema: "ops",
            table: "DepartureBags",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ContainerTypeClasses",
            schema: "references",
            table: "ContainerTypeClasses",
            columns: new[] { "TypeCode", "ClassCode" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_ContainerTypes",
            schema: "references",
            table: "ContainerTypes",
            column: "Code");

        migrationBuilder.AddPrimaryKey(
            name: "PK_Companies",
            schema: "references",
            table: "Companies",
            column: "Code");

        migrationBuilder.AddPrimaryKey(
            name: "PK_BagTrackingEvents",
            schema: "ops",
            table: "BagTrackingEvents",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalFlightReconciliations",
            schema: "ops",
            table: "ArrivalFlightReconciliations",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalFlightPassengers",
            schema: "ops",
            table: "ArrivalFlightPassengers",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalFlights",
            schema: "ops",
            table: "ArrivalFlights",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalDayOffsets",
            schema: "references",
            table: "ArrivalDayOffsets",
            columns: new[] { "AirlineCode", "FlightNumber" });

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalBagEvents",
            schema: "ops",
            table: "ArrivalBagEvents",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_ArrivalBags",
            schema: "ops",
            table: "ArrivalBags",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_AirlineHandlingContractFlightNumbers",
            schema: "references",
            table: "AirlineHandlingContractFlightNumbers",
            column: "Id");

        migrationBuilder.AddPrimaryKey(
            name: "PK_AirlineHandlingContracts",
            schema: "references",
            table: "AirlineHandlingContracts",
            column: "Id");

        migrationBuilder.AddForeignKey(
            name: "FK_AirlineHandlingContractFlightNumbers_AirlineHandlingContrac~",
            schema: "references",
            table: "AirlineHandlingContractFlightNumbers",
            column: "ContractId",
            principalSchema: "references",
            principalTable: "AirlineHandlingContracts",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_AirlineHandlingContracts_Companies_HandlingCompanyCode",
            schema: "references",
            table: "AirlineHandlingContracts",
            column: "HandlingCompanyCode",
            principalSchema: "references",
            principalTable: "Companies",
            principalColumn: "Code",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalBagEvents_ArrivalBags_BagId",
            schema: "ops",
            table: "ArrivalBagEvents",
            column: "BagId",
            principalSchema: "ops",
            principalTable: "ArrivalBags",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalBags_ArrivalFlightPassengers_FlightPassengerId",
            schema: "ops",
            table: "ArrivalBags",
            column: "FlightPassengerId",
            principalSchema: "ops",
            principalTable: "ArrivalFlightPassengers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalFlightPassengers_ArrivalFlights_FlightId",
            schema: "ops",
            table: "ArrivalFlightPassengers",
            column: "FlightId",
            principalSchema: "ops",
            principalTable: "ArrivalFlights",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalFlightReconciliations_ArrivalFlights_FlightId",
            schema: "ops",
            table: "ArrivalFlightReconciliations",
            column: "FlightId",
            principalSchema: "ops",
            principalTable: "ArrivalFlights",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalFlights_Companies_HandlingCompanyCode",
            schema: "ops",
            table: "ArrivalFlights",
            column: "HandlingCompanyCode",
            principalSchema: "references",
            principalTable: "Companies",
            principalColumn: "Code",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_BagTrackingEvents_TrackingPoints_TrackingPointId",
            schema: "ops",
            table: "BagTrackingEvents",
            column: "TrackingPointId",
            principalSchema: "ops",
            principalTable: "TrackingPoints",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureBagEvents_DepartureBags_BagId",
            schema: "ops",
            table: "DepartureBagEvents",
            column: "BagId",
            principalSchema: "ops",
            principalTable: "DepartureBags",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureBags_DepartureFlightPassengers_FlightPassengerId",
            schema: "ops",
            table: "DepartureBags",
            column: "FlightPassengerId",
            principalSchema: "ops",
            principalTable: "DepartureFlightPassengers",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlightPassengers_DepartureFlights_FlightId",
            schema: "ops",
            table: "DepartureFlightPassengers",
            column: "FlightId",
            principalSchema: "ops",
            principalTable: "DepartureFlights",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlightReconciliations_DepartureFlights_FlightId",
            schema: "ops",
            table: "DepartureFlightReconciliations",
            column: "FlightId",
            principalSchema: "ops",
            principalTable: "DepartureFlights",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlights_Companies_HandlingCompanyCode",
            schema: "ops",
            table: "DepartureFlights",
            column: "HandlingCompanyCode",
            principalSchema: "references",
            principalTable: "Companies",
            principalColumn: "Code",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_Hhts_Companies_AssignedCompanyCode",
            schema: "references",
            table: "Hhts",
            column: "AssignedCompanyCode",
            principalSchema: "references",
            principalTable: "Companies",
            principalColumn: "Code",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "FK_TrackingPointAliases_TrackingPoints_TrackingPointId",
            schema: "ops",
            table: "TrackingPointAliases",
            column: "TrackingPointId",
            principalSchema: "ops",
            principalTable: "TrackingPoints",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_UserProfiles_Companies_CompanyCode",
            schema: "references",
            table: "UserProfiles",
            column: "CompanyCode",
            principalSchema: "references",
            principalTable: "Companies",
            principalColumn: "Code",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_UserProfiles_User_UserId",
            schema: "references",
            table: "UserProfiles",
            column: "UserId",
            principalSchema: "identity",
            principalTable: "User",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
    }
}

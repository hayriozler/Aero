using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261212192900_Tracking : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TrackingPointAliasLog",
            schema: "audits",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PrimaryKey = table.Column<string>(type: "jsonb", nullable: false),
                Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrackingPointAliasLog", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TrackingPointLog",
            schema: "audits",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PrimaryKey = table.Column<string>(type: "jsonb", nullable: false),
                Action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                Snapshot = table.Column<string>(type: "jsonb", nullable: false),
                Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrackingPointLog", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "TrackingPoints",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                AirportCode = table.Column<string>(type: "citext", maxLength: 3, nullable: false),
                TerminalCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                Code = table.Column<string>(type: "citext", maxLength: 20, nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                PointType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Stage753 = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                Direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                RequiresContainer = table.Column<bool>(type: "boolean", nullable: false),
                CountsAsAircraftLoad = table.Column<bool>(type: "boolean", nullable: false),
                IsActive = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrackingPoints", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "BagTrackingEvents",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                EventUid = table.Column<Guid>(type: "uuid", nullable: false),
                Source = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                SourceKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Origin = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                TagNumber = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                Direction = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                DepartureBagId = table.Column<long>(type: "bigint", nullable: true),
                ArrivalBagId = table.Column<long>(type: "bigint", nullable: true),
                DepartureFlightId = table.Column<int>(type: "integer", nullable: true),
                ArrivalFlightId = table.Column<int>(type: "integer", nullable: true),
                AirlineCode = table.Column<string>(type: "citext", maxLength: 6, nullable: true),
                FlightNumber = table.Column<string>(type: "citext", maxLength: 7, nullable: true),
                FlightDate = table.Column<DateOnly>(type: "date", nullable: true),
                HandlingCompanyCode = table.Column<string>(type: "citext", maxLength: 20, nullable: true),
                StationCode = table.Column<string>(type: "citext", maxLength: 3, nullable: false),
                EventType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                ResultCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                ReasonCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                TrackingPointId = table.Column<int>(type: "integer", nullable: true),
                RawLocation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                TimeQuality = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                HandheldTerminalId = table.Column<int>(type: "integer", nullable: true),
                UserName = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                TextMessageId = table.Column<long>(type: "bigint", nullable: true),
                ContainerCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                Compartment = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                LoadSequence = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                CorrectsEventId = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BagTrackingEvents", x => x.Id);
                table.ForeignKey(
                    name: "FK_BagTrackingEvents_TrackingPoints_TrackingPointId",
                    column: x => x.TrackingPointId,
                    principalSchema: "ops",
                    principalTable: "TrackingPoints",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "TrackingPointAliases",
            schema: "ops",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TrackingPointId = table.Column<int>(type: "integer", nullable: false),
                Code = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                CreatedBy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedBy = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TrackingPointAliases", x => x.Id);
                table.ForeignKey(
                    name: "FK_TrackingPointAliases_TrackingPoints_TrackingPointId",
                    column: x => x.TrackingPointId,
                    principalSchema: "ops",
                    principalTable: "TrackingPoints",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BagTrackingEvents_AirlineCode_FlightDate",
            schema: "ops",
            table: "BagTrackingEvents",
            columns: new[] { "AirlineCode", "FlightDate" });

        migrationBuilder.CreateIndex(
            name: "IX_BagTrackingEvents_EventUid",
            schema: "ops",
            table: "BagTrackingEvents",
            column: "EventUid",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BagTrackingEvents_HandlingCompanyCode_FlightDate",
            schema: "ops",
            table: "BagTrackingEvents",
            columns: new[] { "HandlingCompanyCode", "FlightDate" });

        migrationBuilder.CreateIndex(
            name: "IX_BagTrackingEvents_Source_SourceKey",
            schema: "ops",
            table: "BagTrackingEvents",
            columns: new[] { "Source", "SourceKey" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BagTrackingEvents_TagNumber",
            schema: "ops",
            table: "BagTrackingEvents",
            column: "TagNumber");

        migrationBuilder.CreateIndex(
            name: "IX_BagTrackingEvents_TrackingPointId",
            schema: "ops",
            table: "BagTrackingEvents",
            column: "TrackingPointId");

        migrationBuilder.CreateIndex(
            name: "IX_TrackingPointAliases_Code",
            schema: "ops",
            table: "TrackingPointAliases",
            column: "Code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_TrackingPointAliases_TrackingPointId",
            schema: "ops",
            table: "TrackingPointAliases",
            column: "TrackingPointId");

        migrationBuilder.CreateIndex(
            name: "IX_TrackingPointAliasLog_Action_Timestamp",
            schema: "audits",
            table: "TrackingPointAliasLog",
            columns: new[] { "Action", "Timestamp" });

        migrationBuilder.CreateIndex(
            name: "IX_TrackingPointLog_Action_Timestamp",
            schema: "audits",
            table: "TrackingPointLog",
            columns: new[] { "Action", "Timestamp" });

        migrationBuilder.CreateIndex(
            name: "IX_TrackingPoints_AirportCode_Code",
            schema: "ops",
            table: "TrackingPoints",
            columns: new[] { "AirportCode", "Code" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "BagTrackingEvents",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "TrackingPointAliases",
            schema: "ops");

        migrationBuilder.DropTable(
            name: "TrackingPointAliasLog",
            schema: "audits");

        migrationBuilder.DropTable(
            name: "TrackingPointLog",
            schema: "audits");

        migrationBuilder.DropTable(
            name: "TrackingPoints",
            schema: "ops");
    }
}

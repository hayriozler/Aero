using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.TextMessageParser.Migrations.Migrations;

/// <summary>
/// Gives the departure/transfer side of the parser its own names, so that the arrival side can have mirror tables: ParsedFlights,
/// ParsedFlightDestinations, FlightEvents, ParsedBaggages, ParsedBaggageOnwards and BaggageEvents become ParsedDepartureFlights,
/// ParsedDepartureFlightDestinations, DepartureFlightEvents, ParsedDepartureBaggages, ParsedDepartureBaggageOnwards and
/// DepartureBaggageEvents (ParsedPassengers and TextMessages are shared and keep their names). Only renames: tables, the
/// foreign key columns, indexes, primary keys, foreign keys and identity sequences, so no row is touched. Down renames back.
/// </summary>
public partial class _20261211191153_RenameToDeparture : Migration
{
    private const string _schema = "ops";

    private static readonly (string Old, string New)[] _tables =
    [
        ("ParsedFlights", "ParsedDepartureFlights"),
        ("ParsedFlightDestinations", "ParsedDepartureFlightDestinations"),
        ("FlightEvents", "DepartureFlightEvents"),
        ("ParsedBaggages", "ParsedDepartureBaggages"),
        ("ParsedBaggageOnwards", "ParsedDepartureBaggageOnwards"),
        ("BaggageEvents", "DepartureBaggageEvents"),
    ];

    // (table by its new name, old column, new column)
    private static readonly (string Table, string Old, string New)[] _columns =
    [
        ("ParsedDepartureFlightDestinations", "ParsedFlightId", "ParsedDepartureFlightId"),
        ("DepartureFlightEvents", "ParsedFlightId", "ParsedDepartureFlightId"),
        ("ParsedDepartureBaggageOnwards", "ParsedBaggageId", "ParsedDepartureBaggageId"),
        ("DepartureBaggageEvents", "ParsedBaggageId", "ParsedDepartureBaggageId"),
    ];

    private static readonly (string Table, string Old, string New)[] _indexes =
    [
        ("ParsedDepartureFlights", "UX_ParsedFlights_Flight", "UX_ParsedDepartureFlights_Flight"),
        ("ParsedDepartureFlightDestinations", "UX_ParsedFlightDestinations_Flight_Airport", "UX_ParsedDepartureFlightDestinations_Flight_Airport"),
        ("DepartureFlightEvents", "IX_FlightEvents_ParsedFlightId", "IX_DepartureFlightEvents_ParsedDepartureFlightId"),
        ("DepartureFlightEvents", "IX_FlightEvents_Unconsumed", "IX_DepartureFlightEvents_Unconsumed"),
        ("DepartureFlightEvents", "UX_FlightEvents_Message", "UX_DepartureFlightEvents_Message"),
        ("ParsedDepartureBaggages", "UX_ParsedBaggages_Tag_Flight", "UX_ParsedDepartureBaggages_Tag_Flight"),
        ("ParsedDepartureBaggages", "IX_ParsedBaggages_AirlineCode_FlightNumber_FlightDate", "IX_ParsedDepartureBaggages_AirlineCode_FlightNumber_FlightDate"),
        ("ParsedDepartureBaggages", "IX_ParsedBaggages_PassengerId", "IX_ParsedDepartureBaggages_PassengerId"),
        ("ParsedDepartureBaggageOnwards", "IX_ParsedBaggageOnwards_ParsedBaggageId", "IX_ParsedDepartureBaggageOnwards_ParsedDepartureBaggageId"),
        ("DepartureBaggageEvents", "IX_BaggageEvents_ParsedBaggageId", "IX_DepartureBaggageEvents_ParsedDepartureBaggageId"),
        ("DepartureBaggageEvents", "IX_BaggageEvents_TagNumber", "IX_DepartureBaggageEvents_TagNumber"),
        ("DepartureBaggageEvents", "IX_BaggageEvents_Unconsumed", "IX_DepartureBaggageEvents_Unconsumed"),
        ("DepartureBaggageEvents", "UX_BaggageEvents_Message_Tag", "UX_DepartureBaggageEvents_Message_Tag"),
    ];

    // Primary keys and foreign keys (renamed with ALTER TABLE ... RENAME CONSTRAINT, which also renames the index behind a primary key).
    private static readonly (string Table, string Old, string New)[] _constraints =
    [
        ("ParsedDepartureFlights", "PK_ParsedFlightId", "PK_ParsedDepartureFlightId"),
        ("ParsedDepartureFlightDestinations", "PK_ParsedFlightDestinationId", "PK_ParsedDepartureFlightDestinationId"),
        ("ParsedDepartureFlightDestinations", "FK_ParsedFlightDestinations_ParsedFlights_ParsedFlightId", "FK_ParsedDepartureFlightDestinations_ParsedDepartureFlights_Pa~"),
        ("DepartureFlightEvents", "PK_FlightEventId", "PK_DepartureFlightEventId"),
        ("DepartureFlightEvents", "FK_FlightEvents_ParsedFlights_ParsedFlightId", "FK_DepartureFlightEvents_ParsedDepartureFlights_ParsedDepartur~"),
        ("DepartureFlightEvents", "FK_FlightEvents_TextMessages_TextMessageId", "FK_DepartureFlightEvents_TextMessages_TextMessageId"),
        ("ParsedDepartureBaggages", "PK_ParsedBaggageId", "PK_ParsedDepartureBaggageId"),
        ("ParsedDepartureBaggages", "FK_ParsedBaggages_ParsedPassengers_PassengerId", "FK_ParsedDepartureBaggages_ParsedPassengers_PassengerId"),
        ("ParsedDepartureBaggageOnwards", "PK_ParsedBaggageOnwardId", "PK_ParsedDepartureBaggageOnwardId"),
        ("ParsedDepartureBaggageOnwards", "FK_ParsedBaggageOnwards_ParsedBaggages_ParsedBaggageId", "FK_ParsedDepartureBaggageOnwards_ParsedDepartureBaggages_Parse~"),
        ("DepartureBaggageEvents", "PK_BaggageEventId", "PK_DepartureBaggageEventId"),
        ("DepartureBaggageEvents", "FK_BaggageEvents_ParsedBaggages_ParsedBaggageId", "FK_DepartureBaggageEvents_ParsedDepartureBaggages_ParsedDepart~"),
        ("DepartureBaggageEvents", "FK_BaggageEvents_TextMessages_TextMessageId", "FK_DepartureBaggageEvents_TextMessages_TextMessageId"),
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (old, @new) in _tables)
            migrationBuilder.RenameTable(name: old, schema: _schema, newName: @new, newSchema: _schema);

        foreach (var (table, old, @new) in _columns)
            migrationBuilder.RenameColumn(name: old, schema: _schema, table: table, newName: @new);

        foreach (var (table, old, @new) in _constraints)
            migrationBuilder.Sql($"""ALTER TABLE {_schema}."{table}" RENAME CONSTRAINT "{old}" TO "{@new}";""");

        foreach (var (table, old, @new) in _indexes)
            migrationBuilder.RenameIndex(name: old, schema: _schema, table: table, newName: @new);

        // The identity sequences keep the old table name when a table is renamed.
        foreach (var (old, @new) in _tables)
            migrationBuilder.Sql($"""ALTER SEQUENCE IF EXISTS {_schema}."{old}_Id_seq" RENAME TO "{@new}_Id_seq";""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (old, @new) in _tables)
            migrationBuilder.Sql($"""ALTER SEQUENCE IF EXISTS {_schema}."{@new}_Id_seq" RENAME TO "{old}_Id_seq";""");

        foreach (var (table, old, @new) in _indexes)
            migrationBuilder.RenameIndex(name: @new, schema: _schema, table: table, newName: old);

        foreach (var (table, old, @new) in _constraints)
            migrationBuilder.Sql($"""ALTER TABLE {_schema}."{table}" RENAME CONSTRAINT "{@new}" TO "{old}";""");

        foreach (var (table, old, @new) in _columns)
            migrationBuilder.RenameColumn(name: @new, schema: _schema, table: table, newName: old);

        foreach (var (old, @new) in _tables)
            migrationBuilder.RenameTable(name: @new, schema: _schema, newName: old, newSchema: _schema);
    }
}

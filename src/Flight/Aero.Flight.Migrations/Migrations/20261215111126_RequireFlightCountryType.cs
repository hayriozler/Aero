using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261215111126_RequireFlightCountryType : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The migrator fills the column first (CountryTypeBackfill); this stops a plain "ef database update" with a clear message.
        migrationBuilder.Sql("""
            DO $guard$
            DECLARE missing text;
            BEGIN
                SELECT string_agg(t || ': ' || n, ', ') INTO missing FROM (
                    SELECT 'ArrivalFlight' AS t, count(*) AS n FROM ops."ArrivalFlight" WHERE "CountryType" IS NULL OR "CountryType" = ''
                    UNION ALL SELECT 'DepartureFlight', count(*) FROM ops."DepartureFlight" WHERE "CountryType" IS NULL OR "CountryType" = ''
                    UNION ALL SELECT 'SeasonalFlightScheduleArrivalFlight', count(*) FROM ops."SeasonalFlightScheduleArrivalFlight" WHERE "CountryType" IS NULL OR "CountryType" = ''
                    UNION ALL SELECT 'SeasonalFlightScheduleDepartureFlight', count(*) FROM ops."SeasonalFlightScheduleDepartureFlight" WHERE "CountryType" IS NULL OR "CountryType" = ''
                ) x WHERE n > 0;
                IF missing IS NOT NULL THEN
                    RAISE EXCEPTION 'Cannot make CountryType required, rows without one remain (%). Run the Flight migrator, which fills them from the route airports first.', missing;
                END IF;
            END $guard$;
            """);

        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalFlight_CountryType_CountryType",
            schema: "ops",
            table: "ArrivalFlight");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlight_CountryType_CountryType",
            schema: "ops",
            table: "DepartureFlight");

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "SeasonalFlightScheduleDepartureFlight",
            type: "character varying(10)",
            maxLength: 10,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "SeasonalFlightScheduleArrivalFlight",
            type: "character varying(10)",
            maxLength: 10,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "DepartureFlight",
            type: "citext",
            maxLength: 1,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "citext",
            oldMaxLength: 1,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "ArrivalFlight",
            type: "citext",
            maxLength: 1,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "citext",
            oldMaxLength: 1,
            oldNullable: true);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalFlight_CountryType_CountryType",
            schema: "ops",
            table: "ArrivalFlight",
            column: "CountryType",
            principalSchema: "metadata",
            principalTable: "CountryType",
            principalColumn: "Code",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlight_CountryType_CountryType",
            schema: "ops",
            table: "DepartureFlight",
            column: "CountryType",
            principalSchema: "metadata",
            principalTable: "CountryType",
            principalColumn: "Code",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_ArrivalFlight_CountryType_CountryType",
            schema: "ops",
            table: "ArrivalFlight");

        migrationBuilder.DropForeignKey(
            name: "FK_DepartureFlight_CountryType_CountryType",
            schema: "ops",
            table: "DepartureFlight");

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "SeasonalFlightScheduleDepartureFlight",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10);

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "SeasonalFlightScheduleArrivalFlight",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10);

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "DepartureFlight",
            type: "citext",
            maxLength: 1,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "citext",
            oldMaxLength: 1);

        migrationBuilder.AlterColumn<string>(
            name: "CountryType",
            schema: "ops",
            table: "ArrivalFlight",
            type: "citext",
            maxLength: 1,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "citext",
            oldMaxLength: 1);

        migrationBuilder.AddForeignKey(
            name: "FK_ArrivalFlight_CountryType_CountryType",
            schema: "ops",
            table: "ArrivalFlight",
            column: "CountryType",
            principalSchema: "metadata",
            principalTable: "CountryType",
            principalColumn: "Code");

        migrationBuilder.AddForeignKey(
            name: "FK_DepartureFlight_CountryType_CountryType",
            schema: "ops",
            table: "DepartureFlight",
            column: "CountryType",
            principalSchema: "metadata",
            principalTable: "CountryType",
            principalColumn: "Code");
    }
}

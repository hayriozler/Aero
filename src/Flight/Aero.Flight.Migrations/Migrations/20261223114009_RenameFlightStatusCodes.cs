using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Flight.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261223114009_RenameFlightStatusCodes : Migration
{
    // Data only, no model change. BIL->INV, OCC->COM (merged), OFF->AIR, TMO->EST, TD->LND, XLD->CNL.
    // Plain SQL on purpose: the billed-flight guard only watches SaveChanges, and billed flights must follow too.
    // Safe to run again, and on a database that already has the new codes: the old codes are the only match.
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TEMP TABLE _flight_status_map (old_code text PRIMARY KEY, new_code text NOT NULL) ON COMMIT DROP;
            INSERT INTO _flight_status_map VALUES
                ('BIL', 'INV'), ('OCC', 'COM'), ('OFF', 'AIR'), ('TMO', 'EST'), ('TD', 'LND'), ('XLD', 'CNL');

            -- The lookup rows first: the new codes, and the corrected names of the ones that stay.
            INSERT INTO metadata."FlightStatus" ("Code", "Name", "Description", "IsUpdatable") VALUES
                ('AIR', 'Airborne',  'Took off and airborne',                      true),
                ('CNL', 'Cancelled', 'Operation cancelled',                        true),
                ('COM', 'Completed', 'Operation completed and resources closed',   true),
                ('DIV', 'Diverted',  'Diverted from operating airport',            true),
                ('EST', 'Estimated', 'Estimated time known and in range',          true),
                ('INV', 'Invoiced',  'Invoiced and locked (final)',                false),
                ('LND', 'Landed',    'Touched down',                               true),
                ('OFB', 'Off block', 'Left the stand (off block)',                 true),
                ('ONB', 'On block',  'Arrived at the stand (on block)',            true),
                ('SKD', 'Scheduled', 'Scheduled (initial status)',                 true)
            ON CONFLICT ("Code") DO UPDATE
                SET "Name" = EXCLUDED."Name", "Description" = EXCLUDED."Description", "IsUpdatable" = EXCLUDED."IsUpdatable";

            -- The flights, the schedule flights and the park position column. Case does not matter on the old code.
            UPDATE ops."ArrivalFlight" t SET "StatusCode" = m.new_code
                FROM _flight_status_map m WHERE upper(t."StatusCode") = m.old_code;
            UPDATE ops."DepartureFlight" t SET "StatusCode" = m.new_code
                FROM _flight_status_map m WHERE upper(t."StatusCode") = m.old_code;
            UPDATE ops."SeasonalFlightScheduleArrivalFlight" t SET "ScheduleFlightStatusCode" = m.new_code
                FROM _flight_status_map m WHERE upper(t."ScheduleFlightStatusCode") = m.old_code;
            UPDATE ops."SeasonalFlightScheduleDepartureFlight" t SET "ScheduleFlightStatusCode" = m.new_code
                FROM _flight_status_map m WHERE upper(t."ScheduleFlightStatusCode") = m.old_code;
            UPDATE ops."ParkPosition" t SET "FlightStatusCode" = m.new_code
                FROM _flight_status_map m WHERE upper(t."FlightStatusCode") = m.old_code;

            -- Tenant settings: the chip colour keys and the auto-close status. A key whose new name exists is dropped.
            DELETE FROM ops."AeroConfiguration" c USING _flight_status_map m
                WHERE c."ConfigurationName" = 'FlightStatus.Color.' || m.old_code
                  AND EXISTS (SELECT 1 FROM ops."AeroConfiguration" n WHERE n."ConfigurationName" = 'FlightStatus.Color.' || m.new_code);
            UPDATE ops."AeroConfiguration" c SET "ConfigurationName" = 'FlightStatus.Color.' || m.new_code
                FROM _flight_status_map m WHERE c."ConfigurationName" = 'FlightStatus.Color.' || m.old_code;
            UPDATE ops."AeroConfiguration" c SET "Value" = m.new_code
                FROM _flight_status_map m
                WHERE c."ConfigurationName" = 'Resources.AutoCloseOnCompletion.StatusCode' AND upper(c."Value") = m.old_code;

            -- Saved rules: a condition or an action on the Status field, one code or a comma list such as DIV,TMO.
            UPDATE ops."RuleCondition" c SET "Value" = (
                    SELECT string_agg(COALESCE(m.new_code, btrim(t.tok)), ',' ORDER BY t.ord)
                    FROM unnest(string_to_array(c."Value", ',')) WITH ORDINALITY AS t(tok, ord)
                    LEFT JOIN _flight_status_map m ON m.old_code = upper(btrim(t.tok)))
                WHERE lower(c."Field") = 'status' AND c."Value" IS NOT NULL
                  AND EXISTS (SELECT 1 FROM unnest(string_to_array(c."Value", ',')) AS u(tok)
                              JOIN _flight_status_map m ON m.old_code = upper(btrim(u.tok)));
            UPDATE ops."RuleAction" a SET "Value" = (
                    SELECT string_agg(COALESCE(m.new_code, btrim(t.tok)), ',' ORDER BY t.ord)
                    FROM unnest(string_to_array(a."Value", ',')) WITH ORDINALITY AS t(tok, ord)
                    LEFT JOIN _flight_status_map m ON m.old_code = upper(btrim(t.tok)))
                WHERE lower(a."TargetField") = 'status' AND a."Value" IS NOT NULL
                  AND EXISTS (SELECT 1 FROM unnest(string_to_array(a."Value", ',')) AS u(tok)
                              JOIN _flight_status_map m ON m.old_code = upper(btrim(u.tok)));

            -- Last: nothing refers to the old lookup rows any more.
            DELETE FROM metadata."FlightStatus" f USING _flight_status_map m WHERE upper(f."Code") = m.old_code;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The merge of OCC into COM cannot be undone, so the old codes are not restored.
    }
}

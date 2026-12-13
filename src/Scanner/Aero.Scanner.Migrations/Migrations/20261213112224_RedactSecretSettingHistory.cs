using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aero.Scanner.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261213112224_RedactSecretSettingHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Data only. The history of the exit password and the device key held their hashes; the value becomes ***, as the
        // audit interceptor records it from now on. The rows themselves (who changed what, and when) stay.
        migrationBuilder.Sql("""
            UPDATE audits."SystemConfigurationLog"
            SET "Snapshot" = jsonb_set("Snapshot", '{Value}',
                CASE WHEN jsonb_typeof("Snapshot" -> 'Value') = 'object'
                     THEN '{"old":"***","new":"***"}'::jsonb
                     ELSE '"***"'::jsonb
                END)
            WHERE lower("PrimaryKey" ->> 'Key') IN ('exitpassword', 'devicekey')
              AND "Snapshot" -> 'Value' IS NOT NULL;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The removed values cannot be restored.
    }
}

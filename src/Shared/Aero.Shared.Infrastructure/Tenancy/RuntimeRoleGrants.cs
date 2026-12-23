using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Aero.Shared.Infrastructure.Tenancy;

/// <summary>
/// Run by a migration project after it has migrated a tenant database: gives the service's restricted run time role
/// only what the service needs. It never creates a role and never grants anything that changes the schema.
/// The role is <c>Tenancy:DatabaseUsers:{interface}:Username</c>; while that setting is empty nothing is done.
/// </summary>
public static class RuntimeRoleGrants
{
    // One DO block, safe to run again (GRANT, REVOKE and ALTER DEFAULT PRIVILEGES can all be repeated).
    // The values arrive as the transaction settings aero.grant_* (set_config below), never inside the SQL text,
    // and every name is formatted with %I.
    private const string _grantSql = """
        DO $grants$
        DECLARE
            runtime_role text := current_setting('aero.grant_role');
            history      text := current_setting('aero.grant_history');
            migrator     text := current_user;
            schema_name  text;
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = runtime_role) THEN
                RAISE EXCEPTION 'The run time database role "%" does not exist. Create it first; the migrations only grant to it.', runtime_role;
            END IF;

            -- Connect to this database only. Roles of the other systems get nothing here and nothing there.
            EXECUTE format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), runtime_role);

            FOREACH schema_name IN ARRAY string_to_array(current_setting('aero.grant_schemas'), ',') LOOP
                -- Use the schema, read and write rows, use sequences. No CREATE on the schema, no TRUNCATE, no DDL.
                EXECUTE format('GRANT USAGE ON SCHEMA %I TO %I', schema_name, runtime_role);
                EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO %I', schema_name, runtime_role);
                EXECUTE format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA %I TO %I', schema_name, runtime_role);

                -- Tables and sequences that a later migration creates (as the migrator) get the same rights.
                EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE %I IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO %I', migrator, schema_name, runtime_role);
                EXECUTE format('ALTER DEFAULT PRIVILEGES FOR ROLE %I IN SCHEMA %I GRANT USAGE, SELECT ON SEQUENCES TO %I', migrator, schema_name, runtime_role);
            END LOOP;

            -- Only the migrator writes the history table. The services never read or change it, and the schema
            -- grant above may have covered it when it lives in one of the schemas.
            IF to_regclass(history) IS NOT NULL THEN
                EXECUTE format('REVOKE ALL ON TABLE %s FROM %I', history::regclass, runtime_role);
            END IF;
        END
        $grants$;
        """;

    /// <summary>
    /// Grants on the database of <paramref name="connection"/> (connected as the migrator) to the role of <paramref name="interfaceName"/>
    /// (<c>Flight</c> or <c>Fids</c>). <paramref name="schemas"/> hold the service tables and sequences; <paramref name="historyTable"/> is
    /// the history table as SQL text, for example <c>public."MigrationHistory"</c>, and gets no rights.
    /// </summary>
    public static async Task ApplyAsync(NpgsqlConnection connection, IConfiguration configuration, string interfaceName,
        IReadOnlyCollection<string> schemas, string historyTable, ILogger logger, CancellationToken ct)
    {
        var role = configuration[$"{DatabaseCredentials.RuntimeUsersSection}:{interfaceName}:Username"];
        if (string.IsNullOrWhiteSpace(role))
        {
            logger.LogInformation("{Section}:{Interface}:Username is empty; no grants for a run time role.", DatabaseCredentials.RuntimeUsersSection, interfaceName);
            return;
        }

        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using (var settings = new NpgsqlCommand(
            "SELECT set_config('aero.grant_role', @role, true), set_config('aero.grant_schemas', @schemas, true), set_config('aero.grant_history', @history, true)",
            connection, transaction))
        {
            settings.Parameters.AddWithValue("role", role);
            settings.Parameters.AddWithValue("schemas", string.Join(',', schemas));
            settings.Parameters.AddWithValue("history", historyTable);
            await settings.ExecuteNonQueryAsync(ct);
        }
        await using (var grants = new NpgsqlCommand(_grantSql, connection, transaction))
            await grants.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation("Granted the run time role {Role} on database {Database}.", role, connection.Database);
    }
}

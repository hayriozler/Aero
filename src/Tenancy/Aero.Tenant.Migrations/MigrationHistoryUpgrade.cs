using Aero.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

// Databases migrated before the history table was named MigrationHistory keep their history in __EFMigrationsHistory.
// It is moved across, so the migrations already applied are not run again.
internal static class MigrationHistoryUpgrade
{
    public static async Task RunAsync(TenantDbContext db, CancellationToken ct = default)
    {
        if (!await db.Database.CanConnectAsync(ct))
            return;

        await db.Database.ExecuteSqlRawAsync(_sql, ct);
    }

    private const string _sql = $$"""
            DO $$
            BEGIN
                IF to_regclass('"__EFMigrationsHistory"') IS NULL THEN
                    RETURN;
                END IF;
                IF to_regclass('"{{TenantDbContext.MigrationHistoryTable}}"') IS NULL THEN
                    ALTER TABLE "__EFMigrationsHistory" RENAME TO "{{TenantDbContext.MigrationHistoryTable}}";
                    ALTER TABLE "{{TenantDbContext.MigrationHistoryTable}}" RENAME CONSTRAINT "PK___EFMigrationsHistory" TO "PK_{{TenantDbContext.MigrationHistoryTable}}";
                ELSE
                    INSERT INTO "{{TenantDbContext.MigrationHistoryTable}}" ("MigrationId", "ProductVersion")
                    SELECT "MigrationId", "ProductVersion" FROM "__EFMigrationsHistory"
                    ON CONFLICT ("MigrationId") DO NOTHING;
                    DROP TABLE "__EFMigrationsHistory";
                END IF;
            END $$;
            """;
}

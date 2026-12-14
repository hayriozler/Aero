using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.MessagePipeline;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Processing;

/// <summary>The migrations on a real, empty PostgreSQL database.</summary>
[Trait("Kind", "Postgres")]
public class MigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact(DisplayName = "Migration: a fresh database migrates to the latest version and the model matches (no pending model changes)")]
    public async Task Fresh_database_matches_the_model()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync();
        await using var db = PostgresFixture.CreateContext(cs);
        Check.True(!db.Database.HasPendingModelChanges(), "The migrations describe the model.");
        await SendAsync(db, BsmText(V, F, N1, P), T0);
        Check.Equal(1, await db.DepartureBaggageEvents.CountAsync(TestContext.Current.CancellationToken), "The pipeline works on the migrated schema.");
    }
}

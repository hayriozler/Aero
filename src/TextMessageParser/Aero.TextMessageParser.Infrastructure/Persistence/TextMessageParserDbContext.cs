using Aero.Shared.Application.Persistence;
using Aero.Shared.Domain;
using Aero.Shared.Domain.Identity;
using Aero.Shared.Infrastructure.Persistence;
using Aero.TextMessageParser.Application.Persistence;
using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Infrastructure.Persistence;

public class TextMessageParserDbContext(DbContextOptions<TextMessageParserDbContext> options)
    : DataStoreContext(options), IDataStoreContext, ITextMessageParserDbContext
{
    public DbSet<TextMessage> TextMessages => Set<TextMessage>();
    public DbSet<TextMessageError> MessageErrors => Set<TextMessageError>();
    public DbSet<ElementError> ElementErrors => Set<ElementError>();
    public DbSet<ParsedBaggage> ParsedBaggages => Set<ParsedBaggage>();
    public DbSet<ParsedPassenger> ParsedPassengers => Set<ParsedPassenger>();
    public DbSet<BaggageEvent> BaggageEvents => Set<BaggageEvent>();
    public DbSet<ParsedFlight> ParsedFlights => Set<ParsedFlight>();
    public DbSet<ParsedFlightDestination> ParsedFlightDestinations => Set<ParsedFlightDestination>();
    public DbSet<FlightEvent> FlightEvents => Set<FlightEvent>();

    private const string _claimSql = @"
        UPDATE ""ops"".""TextMessages""
        SET ""Status"" = '" + TextMessageStatusStore.Processing + @"', ""ProcessingStartedAt"" = {0}, ""AttemptCount"" = ""AttemptCount"" + 1
        WHERE ""Id"" IN (
            SELECT ""Id"" FROM ""ops"".""TextMessages""
            WHERE ""Status"" = '" + TextMessageStatusStore.NotProcessed + @"'
            ORDER BY ""ReceivedAtUtc""
            LIMIT {1}
            FOR UPDATE SKIP LOCKED
        )
        RETURNING ""Id"" AS ""Value""";

    public Task<List<long>> ClaimPendingAsync(DateTime startedAtUtc, int batchSize, CancellationToken cancellationToken) =>
        Database.SqlQueryRaw<long>(_claimSql, startedAtUtc, batchSize).ToListAsync(cancellationToken);

    public virtual async Task<bool> RegisterDuplicateAsync(long textMessageId, DateTime receivedAtUtc, CancellationToken cancellationToken) =>
        await TextMessages
            .Where(m => m.Id == textMessageId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.DuplicateCount, m => m.DuplicateCount + 1)
                .SetProperty(m => m.LastReceivedAt, m => m.LastReceivedAt < receivedAtUtc ? receivedAtUtc : m.LastReceivedAt),
                cancellationToken) > 0;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Ignore<User>();
        modelBuilder.Ignore<Role>();
        modelBuilder.Ignore<UserRole>();
        modelBuilder.Ignore<Permission>();
        modelBuilder.Ignore<RolePermission>();
        modelBuilder.Ignore<RefreshToken>();
        modelBuilder.Ignore<AeroConfiguration>();
    }
}

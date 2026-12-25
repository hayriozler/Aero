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
    public DbSet<ParsedMessageError> ParsedMessageErrors => Set<ParsedMessageError>();
    public DbSet<RejectedMessage> RejectedMessages => Set<RejectedMessage>();
    public DbSet<ParsedElementError> ParsedElementErrors => Set<ParsedElementError>();
    public DbSet<DepartureBaggageEvent> DepartureBaggageEvents => Set<DepartureBaggageEvent>();
    public DbSet<DepartureFlightEvent> DepartureFlightEvents => Set<DepartureFlightEvent>();
    public DbSet<ArrivalBaggageEvent> ArrivalBaggageEvents => Set<ArrivalBaggageEvent>();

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

    public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken) =>
        Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
        {
            await using var transaction = await Database.BeginTransactionAsync(ct);
            await work(ct);
            await transaction.CommitAsync(ct);
        }, cancellationToken);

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

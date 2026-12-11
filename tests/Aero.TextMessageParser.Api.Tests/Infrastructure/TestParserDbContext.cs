using Aero.TextMessageParser.Domain;
using Aero.TextMessageParser.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Api.Tests.Infrastructure;

internal sealed class TestParserDbContext(DbContextOptions<TextMessageParserDbContext> options)
    : TextMessageParserDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TextMessageParserDbContext).Assembly);
        var foreign = modelBuilder.Model.GetEntityTypes()
            .Where(e => e.ClrType.Assembly != typeof(TextMessage).Assembly)
            .Select(e => e.ClrType)
            .ToList();
        foreach (var type in foreign) modelBuilder.Ignore(type);
    }

    // The InMemory provider cannot run ExecuteUpdate; the production statement is covered by the PostgreSQL tests.
    public override async Task<bool> RegisterDuplicateAsync(long textMessageId, DateTime receivedAtUtc, CancellationToken cancellationToken)
    {
        var message = await TextMessages.FirstOrDefaultAsync(m => m.Id == textMessageId, cancellationToken);
        if (message is null)
            return false;
        message.RegisterDuplicate(receivedAtUtc);
        await SaveChangesAsync(cancellationToken);
        return true;
    }
}

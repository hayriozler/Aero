using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Persistence;

public interface ITextMessageParserDbContext
{
    DbSet<TextMessage> TextMessages { get; }
    DbSet<TextMessageError> MessageErrors { get; }
    DbSet<ElementError> ElementErrors { get; }
    DbSet<ParsedOutboundBaggageMessage> ParsedMessages { get; }
    /// <summary>Atomically claims up to <paramref name="batchSize"/> unprocessed messages and returns their ids.</summary>
    Task<List<long>> ClaimPendingAsync(DateTime startedAtUtc, int batchSize, CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

using Aero.TextMessageParser.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aero.TextMessageParser.Application.Persistence;

public interface ITextMessageParserDbContext
{
    DbSet<TextMessage> TextMessages { get; }
    DbSet<TextMessageError> MessageErrors { get; }
    DbSet<ElementError> ElementErrors { get; }
    DbSet<ParsedDepartureBaggage> ParsedDepartureBaggages { get; }
    DbSet<ParsedPassenger> ParsedPassengers { get; }
    DbSet<DepartureBaggageEvent> DepartureBaggageEvents { get; }
    DbSet<ParsedDepartureFlight> ParsedDepartureFlights { get; }
    DbSet<ParsedDepartureFlightDestination> ParsedDepartureFlightDestinations { get; }
    DbSet<DepartureFlightEvent> DepartureFlightEvents { get; }
    DbSet<ParsedArrivalBaggage> ParsedArrivalBaggages { get; }
    DbSet<ArrivalBaggageEvent> ArrivalBaggageEvents { get; }
    /// <summary>Atomically claims up to <paramref name="batchSize"/> unprocessed messages and returns their ids.</summary>
    Task<List<long>> ClaimPendingAsync(DateTime startedAtUtc, int batchSize, CancellationToken cancellationToken);

    /// <summary>
    /// Counts one more receipt of an already stored text message in a single UPDATE (DuplicateCount + 1, LastReceivedAt), so
    /// concurrent duplicates cannot lose a count. Returns false when the row does not exist any more.
    /// </summary>
    Task<bool> RegisterDuplicateAsync(long textMessageId, DateTime receivedAtUtc, CancellationToken cancellationToken);

    /// <summary>Runs <paramref name="work"/> in one transaction, again from the start after a transient database error.</summary>
    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

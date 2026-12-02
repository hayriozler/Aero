using Aero.Flight.Application.Interfaces;
using Aero.Flight.Domain.Ops.MovementMessages;
using Microsoft.EntityFrameworkCore;
using Aero.Flight.Contracts.Responses.Flights;
using Aero.Shared.Application;

namespace Aero.Flight.Application.OpsFlights.MovementMessages;

public sealed record ListMovementMessagesQuery<TMessage>(long FlightId) where TMessage : MovementMessage;

public sealed class ListMovementMessagesQueryHandler<TMessage>(IFlightDbContext db)
    : IQueryHandler<ListMovementMessagesQuery<TMessage>, IReadOnlyList<MovementMessageResponse>>
    where TMessage : MovementMessage
{
    public async Task<IReadOnlyList<MovementMessageResponse>> HandleAsync(ListMovementMessagesQuery<TMessage> query, CancellationToken ct)
    {
        var items = await db.Query<TMessage>()
            .Where(m => m.FlightId == query.FlightId)
            .OrderByDescending(m => m.ReceivedAt)
            .ToListAsync(ct);
        return [.. items.Select(ToResponse)];
    }

    internal static MovementMessageResponse ToResponse(TMessage m) => new(m.Id, m.FlightId, m.MessageType, m.Content, m.ReceivedAt);
}

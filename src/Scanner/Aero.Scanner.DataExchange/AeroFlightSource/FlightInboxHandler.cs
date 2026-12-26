using Aero.Scanner.Application.Flights;
using Aero.Shared.Contracts.Messaging;
using Aero.Shared.Messaging;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

/// <summary>
/// Applies an Aero Flight update from the inbox with <see cref="IFlightSyncService"/>, which also wakes the baggage messages that
/// wait for the flight.
/// </summary>
internal sealed class FlightInboxHandler(IFlightSyncService sync, LiveFlightChanges live) : IInboxHandler
{
    public bool CanHandle(string type, int version) =>
        version == FlightEnvelopes.Version && type is MessageTypes.FlightUpdated or MessageTypes.FlightDeleted;

    public async Task<InboxResult> HandleAsync(MessageEnvelope message, CancellationToken ct)
    {
        if (message.Type == MessageTypes.FlightDeleted)
        {
            if (AeroFlightMessageMapper.MapDeleted(message.Data) is not { } deleted)
                return InboxResult.Skipped;

            live.Record(message.TenantId, deleted.Direction, deleted.Id);
            return await sync.RemoveAsync(deleted.Direction, deleted.Id, ct) ? InboxResult.Done : InboxResult.Skipped;
        }

        if (AeroFlightMessageMapper.Map(message.Data) is not { } flight)
            return InboxResult.Skipped;

        // Flights far from today are not kept: the window is 2 days either side of the day the update was received.
        if (Math.Abs((flight.ScheduledUtc - message.OccurredAtUtc.UtcDateTime).TotalDays) > AeroFlightSourceOptions.WindowDays + 1)
            return InboxResult.Skipped;

        // Noted before the apply: the start-up load must not write over a flight that is being changed now.
        live.Record(message.TenantId, flight.Direction, flight.RemoteId);
        await sync.ApplyAsync([flight], ct);
        return InboxResult.Done;
    }
}

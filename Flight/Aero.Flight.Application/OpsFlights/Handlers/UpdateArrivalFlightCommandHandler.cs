using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Shared.Application;

namespace Aero.Flight.Application.OpsFlights.Handlers;

public sealed class UpdateArrivalFlightCommandHandler(IFlightUpdateService updateService)
    : ICommandHandler<UpdateArrivalFlightCommand, UpdateFlightResult>
{
    public Task<UpdateFlightResult> HandleAsync(UpdateArrivalFlightCommand command, CancellationToken ct) =>
        updateService.ReplaceArrivalAsync(command.Id, command.Request, ct);
}

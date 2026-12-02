using Aero.Flight.Application.OpsFlights.Commands;
using Aero.Shared.Application;

namespace Aero.Flight.Application.OpsFlights.Handlers;

public sealed class UpdateDepartureFlightCommandHandler(IFlightUpdateService updateService)
    : ICommandHandler<UpdateDepartureFlightCommand, UpdateFlightResult>
{
    public Task<UpdateFlightResult> HandleAsync(UpdateDepartureFlightCommand command, CancellationToken ct) =>
        updateService.ReplaceDepartureAsync(command.Id, command.Request, ct);
}

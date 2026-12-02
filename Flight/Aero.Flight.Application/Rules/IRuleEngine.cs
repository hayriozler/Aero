using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;

namespace Aero.Flight.Application.Rules;


public interface IRuleEngine
{
    Task EvaluateAsync(RuleTrigger trigger, OpsFlight flight, CancellationToken ct);
}

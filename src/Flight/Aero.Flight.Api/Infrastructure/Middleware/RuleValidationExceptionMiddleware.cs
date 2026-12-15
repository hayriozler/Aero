using Aero.Flight.Domain.Ops;
using Aero.Flight.Domain.Rules;
using Aero.Shared.WebUtilities;

namespace Aero.Flight.Api.Infrastructure.Middleware;

public sealed class RuleValidationExceptionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await next(ctx);
        }
        catch (RuleValidationException ex)
        {
            await ApiResult.BadRequest(ctx, "RULE_VALIDATION_FAILED", ex.Message).ExecuteAsync(ctx);
        }
        catch (MissingRouteAirportException ex)
        {
            await ApiResult.BadRequest(ctx, "ROUTE_AIRPORT_MISSING", ex.Message).ExecuteAsync(ctx);
        }
        catch (BilledFlightException ex)
        {
            await ApiResult.Conflict(ctx, "FLIGHT_BILLED", ex.Message).ExecuteAsync(ctx);
        }
    }
}

using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
namespace Aero.Shared.WebUtilities.Validations;

public sealed class EndPointValidationFilter<T> : IEndpointFilter
{
    private static int _warned;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var services = context.HttpContext.RequestServices;
        var validator = services.GetService<IValidator<T>>();
        if (validator is null)
        {
            if (Interlocked.Exchange(ref _warned, 1) == 0)
                services.GetService<ILoggerFactory>()?.CreateLogger<EndPointValidationFilter<T>>()
                    .LogWarning("No IValidator<{Type}> is registered; requests are not validated.", typeof(T).Name);
            return await next(context);
        }

        var argument = context.Arguments.OfType<T>().FirstOrDefault();
        if (argument is null)
            return await next(context);

        var result = await validator.ValidateAsync(argument, context.HttpContext.RequestAborted);
        if (!result.IsValid)
            return TypedResults.ValidationProblem(result.ToDictionary());

        return await next(context);
    }
}

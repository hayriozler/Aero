using System.Net;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Aero.Scanner.WebApp.Services;

public sealed class ApiAccessNotifier
{
    public event Action<string>? Denied;

    public void Report(HttpStatusCode status) => Denied?.Invoke(status == HttpStatusCode.Forbidden
        ? "You do not have permission to do that. Ask an administrator if you need access."
        : "Your session has expired. Please sign in again.");
}

public sealed class CircuitServicesAccessor
{
    private static readonly AsyncLocal<IServiceProvider> _current = new();

    public IServiceProvider? Services
    {
        get => _current.Value;
        set => _current.Value = value!;
    }
}

internal sealed class CircuitServicesHandler(CircuitServicesAccessor accessor, IServiceProvider services) : CircuitHandler
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            accessor.Services = services;
            await next(context);
            accessor.Services = null;
        };
}

using Aero.Flight.Contracts.Topology;
using RabbitMQ.Client;
using System.Text;

namespace Aero.Fids.Web.BackgroundServices;

internal static class MessageTenant
{
    public static string? Read(IReadOnlyBasicProperties? properties)
    {
        if (properties?.Headers is { } headers && headers.TryGetValue(MessageHeaders.Tenant, out var raw))
        {
            return raw switch
            {
                byte[] bytes => Encoding.UTF8.GetString(bytes),
                string text => text,
                _ => raw?.ToString(),
            };
        }

        return null;
    }
}

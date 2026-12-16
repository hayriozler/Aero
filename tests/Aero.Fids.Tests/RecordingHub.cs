using Aero.Fids.Web.Boards;
using Microsoft.AspNetCore.SignalR;

namespace Aero.Fids.Tests;

// Records what would be sent over /hubs/board: the connections or groups addressed, and each message.
internal sealed class RecordingHub : IHubContext<BoardHub>, IHubClients, IClientProxy
{
    private readonly List<string> _current = [];

    public List<string> Targets { get; } = [];
    public List<string> Methods { get; } = [];
    public List<(string Target, string Method, object? Payload)> Sent { get; } = [];

    public IHubClients Clients => this;
    public IGroupManager Groups => throw new NotSupportedException();

    public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
    {
        Methods.Add(method);
        Sent.AddRange(_current.Select(t => (t, method, args.Length > 0 ? args[0] : null)));
        return Task.CompletedTask;
    }

    private IClientProxy To(IReadOnlyList<string> targets)
    {
        _current.Clear();
        _current.AddRange(targets);
        Targets.AddRange(targets);
        return this;
    }

    IClientProxy IHubClients<IClientProxy>.Clients(IReadOnlyList<string> connectionIds) => To(connectionIds);
    IClientProxy IHubClients<IClientProxy>.Group(string groupName) => To([groupName]);
    IClientProxy IHubClients<IClientProxy>.Client(string connectionId) => To([connectionId]);

    IClientProxy IHubClients<IClientProxy>.All => throw new NotSupportedException();
    IClientProxy IHubClients<IClientProxy>.AllExcept(IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();
    IClientProxy IHubClients<IClientProxy>.GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();
    IClientProxy IHubClients<IClientProxy>.Groups(IReadOnlyList<string> groupNames) => throw new NotSupportedException();
    IClientProxy IHubClients<IClientProxy>.User(string userId) => throw new NotSupportedException();
    IClientProxy IHubClients<IClientProxy>.Users(IReadOnlyList<string> userIds) => throw new NotSupportedException();
}

using Aero.Fids.Application.Clients;
using Aero.Fids.Domain;
using Aero.Fids.Web.Boards;

namespace Aero.Fids.Tests;

public class ScreenRestarterTests
{
    private readonly RecordingHub _hub = new();
    private readonly ScreenRestarter _restarter;

    public ScreenRestarterTests()
    {
        var clients = new ConnectedClientsRegistry();
        clients.Register("hall", Screen("LTBA", "Hall", null));
        clients.Register("bank-1", Screen("LTBA", "Bank", 1));
        clients.Register("bank-2", Screen("LTBA", "Bank", 2));
        clients.Register("other-tenant", Screen("ZZMB", "Hall", null));
        _restarter = new ScreenRestarter(_hub, clients);
    }

    [Theory]
    [InlineData("Hall", null, "hall")]
    [InlineData("Hall", 1, "hall")]
    [InlineData("Bank", null, "bank-1,bank-2")]
    [InlineData("Bank", 2, "bank-2")]
    [InlineData(null, null, "bank-1,bank-2,hall")]
    public async Task Only_the_targeted_screens_of_the_tenant_are_told(string? name, int? screen, string expected)
    {
        var told = await _restarter.RestartAsync("LTBA", name, screen, TestContext.Current.CancellationToken);

        Assert.Equal(expected.Split(','), _hub.Targets.Order());
        Assert.Equal(_hub.Targets.Count, told);
        Assert.Equal(["reloadScreen"], _hub.Methods);
    }

    [Fact]
    public async Task Nothing_is_sent_when_no_screen_matches()
    {
        Assert.Equal(0, await _restarter.RestartAsync("LTBA", "Gone", null, TestContext.Current.CancellationToken));
        Assert.Empty(_hub.Methods);
    }

    private static ConnectedClientInfo Screen(string tenant, string name, int? position) =>
        new(tenant, name, "DepartureFlightList", null, position is null ? null : name, position, DateTimeOffset.UnixEpoch);
}

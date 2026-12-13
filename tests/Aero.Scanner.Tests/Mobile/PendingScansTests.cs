using Aero.Scanner.Mobile.Services;

namespace Aero.Scanner.Tests.Mobile;

/// <summary>
/// When the handheld reuses a scan id. The app targets Android only, so this project compiles the one class from its source.
/// </summary>
public class PendingScansTests
{
    [Fact(DisplayName = "The id is kept until success, for the same bag and the same choices only")]
    public void Reuse()
    {
        var scans = new PendingScans();

        var load = scans.IdFor("departure:1", "load:7");
        Assert.NotEqual(Guid.Empty, load);
        Assert.Equal(load, scans.IdFor("departure:1", "load:7"));

        // Another bag has its own id and leaves this one.
        Assert.NotEqual(load, scans.IdFor("departure:2", "load:7"));
        Assert.Equal(load, scans.IdFor("departure:1", "load:7"));

        scans.Done("departure:1");
        Assert.NotEqual(load, scans.IdFor("departure:1", "load:7"));
    }

    [Fact(DisplayName = "Another action on the bag ends the id of the one before it")]
    public void Replaced_by_another_action()
    {
        var scans = new PendingScans();

        var load = scans.IdFor("departure:1", "load:7");
        Assert.NotEqual(load, scans.IdFor("departure:1", "unload:7"));
        Assert.NotEqual(load, scans.IdFor("departure:1", "load:7"));
    }
}

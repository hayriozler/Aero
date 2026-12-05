using Aero.Fids.Application;
using Aero.Fids.Domain.Settings;

namespace Aero.Fids.Tests;

public class TenantTimeZoneLoaderTests
{
    [Fact]
    public async Task The_time_zone_comes_from_the_fids_settings()
    {
        var factory = new InMemoryFidsFactory();
        await using (var db = factory.Create(InMemoryFidsFactory.ConnectionString))
        {
            db.FidsSettingSet.Add(FidsSetting.Create(FidsSettingKeys.TimeZone, "Europe/Amsterdam"));
            await db.SaveChangesAsync(default);
        }

        var zones = new TenantTimeZones();
        var loaded = await new TenantTimeZoneLoader(factory, new FakeFidsTenantStore(), zones).LoadAsync(FakeFidsTenantStore.TenantId, default);

        Assert.True(loaded);
        Assert.Equal("Europe/Amsterdam", zones.Get(FakeFidsTenantStore.TenantId));
    }

    [Fact]
    public async Task Without_the_setting_the_time_zone_stays_unknown()
    {
        var zones = new TenantTimeZones();
        var loaded = await new TenantTimeZoneLoader(new InMemoryFidsFactory(), new FakeFidsTenantStore(), zones)
            .LoadAsync(FakeFidsTenantStore.TenantId, default);

        Assert.False(loaded);
        Assert.False(zones.IsKnown(FakeFidsTenantStore.TenantId));
    }
}

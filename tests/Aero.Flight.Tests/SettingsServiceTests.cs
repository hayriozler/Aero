using Aero.Flight.Application.Settings;
using Aero.Flight.Contracts.Settings;
using Aero.Flight.Infrastructure.Persistence;
using Aero.Shared.Application.Managers;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Aero.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Aero.Flight.Tests;

public class SettingsServiceTests
{
    private static (SettingsService Service, AeroConfigManager Manager, AeroFlightDbContext Db) Create(string name)
    {
        var db = new AeroFlightDbContext(new DbContextOptionsBuilder<AeroFlightDbContext>().UseInMemoryDatabase(name).Options);
        var cache = new MemoryCache(new MemoryCacheOptions());
        var tenant = new FakeTenant();
        return (new SettingsService(db, cache, tenant), new AeroConfigManager(db, cache, tenant), db);
    }

    [Fact]
    public async Task Create_stores_the_row_and_lists_it_with_all_its_fields()
    {
        var (service, _, _) = Create(nameof(Create_stores_the_row_and_lists_it_with_all_its_fields));

        var result = await service.CreateAsync(new SettingRequest(" Gantt.Test.Color ", "#123456", "COLOR", "A test color"), CancellationToken.None);

        Assert.Equal(SettingSaveStatus.Saved, result.Status);
        var listed = Assert.Single(await service.ListAsync(CancellationToken.None));
        Assert.Equal(("Gantt.Test.Color", "#123456", "color", "A test color", true), (listed.Name, listed.Value, listed.ConfigType, listed.Description, listed.IsUpdateable));
    }

    [Fact]
    public async Task Create_rejects_a_duplicate_name_and_an_invalid_value()
    {
        var (service, _, _) = Create(nameof(Create_rejects_a_duplicate_name_and_an_invalid_value));
        await service.CreateAsync(new SettingRequest("A.B", "1", "int", null), CancellationToken.None);

        Assert.Equal(SettingSaveStatus.Duplicate,
            (await service.CreateAsync(new SettingRequest("A.B", "2", "int", null), CancellationToken.None)).Status);
        Assert.Equal(SettingSaveStatus.Invalid,
            (await service.CreateAsync(new SettingRequest("A.C", "red;evil", "color", null), CancellationToken.None)).Status);
        Assert.Equal(SettingSaveStatus.Invalid,
            (await service.CreateAsync(new SettingRequest("bad name", "1", "int", null), CancellationToken.None)).Status);
        Assert.Single(await service.ListAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Update_changes_value_type_and_description_and_refreshes_the_cached_value()
    {
        var (service, manager, _) = Create(nameof(Update_changes_value_type_and_description_and_refreshes_the_cached_value));
        await service.CreateAsync(new SettingRequest("Gantt.Test.Color", "#111111", "color", null), CancellationToken.None);
        Assert.Equal("#111111", await manager.GetAsync("Gantt.Test.Color", CancellationToken.None));

        var result = await service.UpdateAsync("Gantt.Test.Color", new SettingRequest("ignored", "green", "string", "now text"), CancellationToken.None);

        Assert.Equal(SettingSaveStatus.Saved, result.Status);
        Assert.Equal("green", await manager.GetAsync("Gantt.Test.Color", CancellationToken.None));
        var row = Assert.Single(await service.ListAsync(CancellationToken.None));
        Assert.Equal(("Gantt.Test.Color", "green", "string", "now text"), (row.Name, row.Value, row.ConfigType, row.Description));
    }

    [Fact]
    public async Task Update_validates_by_type_and_reports_unknown_and_protected_rows()
    {
        var (service, _, db) = Create(nameof(Update_validates_by_type_and_reports_unknown_and_protected_rows));
        await service.CreateAsync(new SettingRequest("A.Color", "#111111", "color", null), CancellationToken.None);
        db.Add(AeroConfiguration.Create("Locked.Value", "x", "string", isVisible: true, isUpdateable: false));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(SettingSaveStatus.Invalid,
            (await service.UpdateAsync("A.Color", new SettingRequest("A.Color", "red;evil", "color", null), CancellationToken.None)).Status);
        Assert.Equal(SettingSaveStatus.NotFound,
            (await service.UpdateAsync("Nope", new SettingRequest("Nope", "x", "string", null), CancellationToken.None)).Status);
        Assert.Equal(SettingSaveStatus.ReadOnly,
            (await service.UpdateAsync("Locked.Value", new SettingRequest("Locked.Value", "y", "string", null), CancellationToken.None)).Status);
        Assert.Equal("#111111", (await service.ListAsync(CancellationToken.None)).Single(s => s.Name == "A.Color").Value);
    }

    [Fact]
    public async Task Delete_removes_the_row_and_the_cached_value_but_not_a_protected_row()
    {
        var (service, manager, db) = Create(nameof(Delete_removes_the_row_and_the_cached_value_but_not_a_protected_row));
        await service.CreateAsync(new SettingRequest("A.Gone", "1", "int", null), CancellationToken.None);
        db.Add(AeroConfiguration.Create("Locked.Value", "x", "string", isVisible: true, isUpdateable: false));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.Equal("1", await manager.GetAsync("A.Gone", CancellationToken.None));

        Assert.Equal(SettingSaveStatus.Saved, (await service.DeleteAsync("A.Gone", CancellationToken.None)).Status);
        Assert.Null(await manager.GetAsync("A.Gone", CancellationToken.None));
        Assert.Equal(SettingSaveStatus.NotFound, (await service.DeleteAsync("A.Gone", CancellationToken.None)).Status);
        Assert.Equal(SettingSaveStatus.ReadOnly, (await service.DeleteAsync("Locked.Value", CancellationToken.None)).Status);
        Assert.Equal(["Locked.Value"], (await service.ListAsync(CancellationToken.None)).Select(s => s.Name));
    }

    [Fact]
    public async Task List_includes_hidden_rows()
    {
        var (service, _, db) = Create(nameof(List_includes_hidden_rows));
        db.Add(AeroConfiguration.Create("Hidden.Value", "x", "string", isVisible: false));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Single(await service.ListAsync(CancellationToken.None));
    }

    private sealed class FakeTenant : ITenantContext
    {
        public string TenantId => "AYT";
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public void Set(TenantInfo tenant) { }
    }
}

using Aero.Fids.Application.Persistence;
using Aero.Fids.Application.ScreenDesigns;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Boards;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Tenancy;
using Microsoft.EntityFrameworkCore;
using System.IO.Compression;
using System.Text;

namespace Aero.Fids.Tests;

public class ScreenDesignPackageTests
{
    [Fact]
    public void A_zip_of_one_folder_is_read_as_that_folders_contents()
    {
        var files = ScreenDesignPackage.ReadZip(Zip(
            ("my-design/index.html", "<html></html>"), ("my-design/css/board.css", "body{}"),
            ("my-design/.DS_Store", "x"), ("__MACOSX/my-design/._index.html", "x")));

        Assert.Equal(["index.html", "css/board.css"], files.Select(f => f.Path));
        Assert.Equal("index.html", ScreenDesignPackage.FindEntryFile(files));
    }

    [Theory]
    [InlineData("../escape.js")]
    [InlineData("/rooted.js")]
    [InlineData("a/../../b.js")]
    [InlineData("c:/windows.js")]
    public void Paths_outside_the_design_are_rejected(string path) =>
        Assert.Throws<FidsValidationException>(() => ScreenDesignPackage.NormalizePath(path));

    [Fact]
    public void Only_static_web_files_are_accepted()
    {
        var ex = Assert.Throws<FidsValidationException>(() =>
            ScreenDesignPackage.ReadZip(Zip(("index.html", "<html></html>"), ("tool.exe", "MZ"))));

        Assert.Contains("tool.exe", ex.Message);
    }

    [Fact]
    public void A_design_without_a_page_to_open_is_rejected()
    {
        var files = ScreenDesignPackage.ReadZip(Zip(("a.html", "a"), ("b.html", "b")));

        Assert.Throws<FidsValidationException>(() => ScreenDesignPackage.FindEntryFile(files));
    }

    [Fact]
    public void A_file_over_the_limit_is_rejected_whatever_the_zip_claims()
    {
        var big = new string('x', ScreenDesignPackage.MaxFileBytes + 1);

        Assert.Throws<FidsValidationException>(() => ScreenDesignPackage.ReadZip(Zip(("index.html", big))));
    }

    [Fact]
    public void Written_zips_read_back_the_same()
    {
        var files = new List<PackageFile> { new("index.html", [1, 2]), new("js/app.js", [3]) };

        var read = ScreenDesignPackage.ReadZip(new MemoryStream(ScreenDesignPackage.WriteZip(files)));

        Assert.Equal(files.Select(f => (f.Path, f.Content.Length)), read.OrderByDescending(f => f.Path == "index.html").Select(f => (f.Path, f.Content.Length)));
    }

    [Fact]
    public void The_kits_copies_of_the_sdk_and_signalr_are_left_out_of_an_upload()
    {
        var files = ScreenDesignPackage.ReadZip(Zip(
            ("kit/index.html", "<html></html>"),
            ("kit/sdk/v1/fids-client.js", "old sdk"),
            ("kit/lib/signalr/signalr.min.js", "signalr"),
            ("kit/js/lib.js", "kept")));

        Assert.Equal(["index.html", "js/lib.js"], files.Select(f => f.Path).Order());
    }

    internal static MemoryStream Zip(params (string Path, string Content)[] entries)
    {
        var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                using var stream = archive.CreateEntry(path).Open();
                stream.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        buffer.Position = 0;
        return buffer;
    }
}

public class ScreenDesignResolutionTests
{
    private const string _tenantId = FakeFidsTenantStore.TenantId;

    [Fact]
    public async Task A_tenant_without_designs_shows_the_base_design()
    {
        var (_, resolver, _) = Setup();

        var design = await resolver.ResolveAsync(_tenantId, DisplayClientTypes.DepartureFlightList, null, TestContext.Current.CancellationToken);

        Assert.Equal("standard", design?.BaseKey);
    }

    [Fact]
    public async Task Nothing_shows_a_type_no_design_supports()
    {
        var (_, resolver, _) = Setup();

        Assert.Null(await resolver.ResolveAsync(_tenantId, DisplayClientTypes.Spot, null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_default_design_is_shown_only_once_published()
    {
        var (factory, resolver, notifier) = Setup();
        await using var db = factory.Create(InMemoryFidsFactory.ConnectionString);
        var service = Service(db, resolver, notifier);
        var design = await service.CreateFromBaseAsync("Dark", DisplayClientTypes.DepartureFlightList, null, "standard", TestContext.Current.CancellationToken);
        await service.SetDefaultAsync(design.Id, true, TestContext.Current.CancellationToken);

        Assert.Equal("standard", (await resolver.ResolveAsync(_tenantId, DisplayClientTypes.DepartureFlightList, null, TestContext.Current.CancellationToken))?.BaseKey);

        var version = (await service.ListVersionsAsync(design.Id, TestContext.Current.CancellationToken)).Single();
        await service.PublishAsync(design.Id, version.Id, TestContext.Current.CancellationToken);
        var resolved = await resolver.ResolveAsync(_tenantId, DisplayClientTypes.DepartureFlightList, null, TestContext.Current.CancellationToken);

        Assert.Equal((design.Id, version.Id, "index.html"), (resolved?.DesignId, resolved?.VersionId, resolved?.EntryFile));
        Assert.True(notifier.Count >= 2);
    }

    [Fact]
    public async Task A_display_clients_own_design_wins_over_the_default()
    {
        var (factory, resolver, notifier) = Setup();
        await using var db = factory.Create(InMemoryFidsFactory.ConnectionString);
        var service = Service(db, resolver, notifier);
        var byDefault = await PublishedAsync(service, "Default", DisplayClientTypes.ArrivalFlightList);
        var own = await PublishedAsync(service, "Own", DisplayClientTypes.ArrivalFlightList);
        await service.SetDefaultAsync(byDefault, true, TestContext.Current.CancellationToken);

        Assert.Equal(own, (await resolver.ResolveAsync(_tenantId, DisplayClientTypes.ArrivalFlightList, own, TestContext.Current.CancellationToken))?.DesignId);
        Assert.Equal(byDefault, (await resolver.ResolveAsync(_tenantId, DisplayClientTypes.ArrivalFlightList, null, TestContext.Current.CancellationToken))?.DesignId);
    }

    [Fact]
    public async Task One_default_per_screen_type()
    {
        var (factory, resolver, notifier) = Setup();
        await using var db = factory.Create(InMemoryFidsFactory.ConnectionString);
        var service = Service(db, resolver, notifier);
        var first = await PublishedAsync(service, "First", DisplayClientTypes.Gate);
        var second = await PublishedAsync(service, "Second", DisplayClientTypes.Gate);

        await service.SetDefaultAsync(first, true, TestContext.Current.CancellationToken);
        await service.SetDefaultAsync(second, true, TestContext.Current.CancellationToken);

        Assert.Equal(["Second"], (await service.ListAsync(TestContext.Current.CancellationToken)).Where(d => d.IsDefault).Select(d => d.Name));
    }

    [Fact]
    public async Task A_design_in_use_and_the_published_version_cannot_be_deleted()
    {
        var (factory, resolver, notifier) = Setup();
        await using var db = factory.Create(InMemoryFidsFactory.ConnectionString);
        var service = Service(db, resolver, notifier);
        var designId = await PublishedAsync(service, "Used", DisplayClientTypes.Counter);
        var client = DisplayClient.Create("CNT-01", DisplayClientTypes.Counter, "01", null, 1, DateTimeOffset.UtcNow);
        client.UseScreenDesign(designId, DateTimeOffset.UtcNow);
        db.DisplayClientSet.Add(client);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var published = (await service.ListVersionsAsync(designId, TestContext.Current.CancellationToken)).Single();

        var inUse = await Assert.ThrowsAsync<FidsValidationException>(() => service.DeleteAsync(designId, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<FidsValidationException>(() => service.DeleteVersionAsync(designId, published.Id, TestContext.Current.CancellationToken));

        Assert.Contains("CNT-01", inUse.Message);
    }

    [Fact]
    public async Task Files_are_served_only_from_the_version_they_belong_to()
    {
        var (factory, resolver, notifier) = Setup();
        await using var db = factory.Create(InMemoryFidsFactory.ConnectionString);
        var service = Service(db, resolver, notifier);
        var design = await service.CreateFromZipAsync("Zip", DisplayClientTypes.DepartureFlightList, null,
            ScreenDesignPackageTests.Zip(("index.html", "<p>v1</p>")), TestContext.Current.CancellationToken);
        var version = (await service.ListVersionsAsync(design.Id, TestContext.Current.CancellationToken)).Single();

        var file = await resolver.GetFileAsync(_tenantId, design.Id, version.Id, "index.html", TestContext.Current.CancellationToken);
        var otherDesign = await resolver.GetFileAsync(_tenantId, design.Id + 1, version.Id, "index.html", TestContext.Current.CancellationToken);

        Assert.Equal("<p>v1</p>", Encoding.UTF8.GetString(file!.Content));
        Assert.StartsWith("text/html", file.ContentType);
        Assert.Null(otherDesign);
    }

    [Fact]
    public async Task Edits_are_saved_as_the_next_version_and_leave_the_old_one_as_it_was()
    {
        var (factory, resolver, notifier) = Setup();
        await using var db = factory.Create(InMemoryFidsFactory.ConnectionString);
        var service = Service(db, resolver, notifier);
        var design = await service.CreateFromZipAsync("Edit", DisplayClientTypes.DepartureFlightList, null,
            ScreenDesignPackageTests.Zip(("index.html", "<p>v1</p>"), ("old.css", "a{}"), ("logo.png", "png")), TestContext.Current.CancellationToken);
        var v1 = (await service.ListVersionsAsync(design.Id, TestContext.Current.CancellationToken)).Single();

        var v2 = await service.SaveVersionAsync(design.Id, v1.Id, new Dictionary<string, string?>
        {
            ["index.html"] = "<p>v2</p>",
            ["css/new.css"] = "b{}",
            ["old.css"] = null,
        }, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, v2.Number);
        Assert.Equal("Edited from version 1", v2.Note);
        Assert.Equal(["css/new.css", "index.html", "logo.png"], (await service.ListFilesAsync(design.Id, v2.Id, TestContext.Current.CancellationToken)).Select(f => f.Path).Order());
        Assert.Equal("<p>v2</p>", await service.ReadTextFileAsync(design.Id, v2.Id, "index.html", TestContext.Current.CancellationToken));
        Assert.Equal("<p>v1</p>", await service.ReadTextFileAsync(design.Id, v1.Id, "index.html", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Only_text_files_can_be_edited()
    {
        var (factory, resolver, notifier) = Setup();
        await using var db = factory.Create(InMemoryFidsFactory.ConnectionString);
        var service = Service(db, resolver, notifier);
        var design = await service.CreateFromZipAsync("Binary", DisplayClientTypes.DepartureFlightList, null,
            ScreenDesignPackageTests.Zip(("index.html", "<p></p>"), ("logo.png", "png")), TestContext.Current.CancellationToken);
        var v1 = (await service.ListVersionsAsync(design.Id, TestContext.Current.CancellationToken)).Single();

        await Assert.ThrowsAsync<FidsValidationException>(() =>
            service.SaveVersionAsync(design.Id, v1.Id, new Dictionary<string, string?> { ["logo.png"] = "text" }, null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<FidsValidationException>(() => service.ReadTextFileAsync(design.Id, v1.Id, "logo.png", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<FidsValidationException>(() =>
            service.SaveVersionAsync(design.Id, v1.Id, new Dictionary<string, string?> { ["index.html"] = null }, null, TestContext.Current.CancellationToken));
    }

    private static async Task<long> PublishedAsync(ScreenDesignService service, string name, string type)
    {
        var design = await service.CreateFromBaseAsync(name, type, null, "standard", default);
        var version = (await service.ListVersionsAsync(design.Id, default)).Single();
        await service.PublishAsync(design.Id, version.Id, default);
        return design.Id;
    }

    private static (InMemoryFidsFactory Factory, ScreenDesignResolver Resolver, CountingNotifier Notifier) Setup()
    {
        var factory = new InMemoryFidsFactory();
        return (factory, new ScreenDesignResolver(factory, new FakeFidsTenantStore(), new FakeBaseDesigns()), new CountingNotifier());
    }

    private static ScreenDesignService Service(IFidsDbContext db, IScreenDesignResolver resolver, IScreenDesignNotifier notifier) =>
        new(db, new FakeTenantContext(), new FakeBaseDesigns(), resolver, notifier, TimeProvider.System);

    private sealed class CountingNotifier : IScreenDesignNotifier
    {
        public int Count { get; private set; }

        public Task DesignsChangedAsync(string tenantId, CancellationToken ct)
        {
            Count++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBaseDesigns : IBaseScreenDesigns
    {
        private static readonly BaseScreenDesign _standard = new("standard", "Standard", "", "index.html",
            [DisplayClientTypes.DepartureFlightList, DisplayClientTypes.ArrivalFlightList, DisplayClientTypes.Counter, DisplayClientTypes.Gate]);

        private static readonly IReadOnlyList<PackageFile> _files = [new("index.html", Encoding.UTF8.GetBytes("<html></html>"))];

        public IReadOnlyList<BaseScreenDesign> All => [_standard];
        public BaseScreenDesign? Find(string key) => key == _standard.Key ? _standard : null;
        public BaseScreenDesign? ForScreenType(string screenType) => _standard.Supports(screenType) ? _standard : null;
        public PackageFile? GetFile(string key, string path) => _files.FirstOrDefault(f => f.Path == path);
        public IReadOnlyList<PackageFile> GetFiles(string key) => _files;
    }

    private sealed class FakeTenantContext : ITenantContext
    {
        public string TenantId => _tenantId;
        public bool IsResolved => true;
        public string? GetSettingValue(string key) => null;
        public Task<string?> GetSettingValueAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
        public void Set(TenantInfo tenant) { }
    }
}

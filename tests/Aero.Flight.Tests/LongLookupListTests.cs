using System.Diagnostics;
using System.Text.Json;
using Aero.Flight.Web.Services.Metadatas;
using Aero.Flight.Web.Shared;

namespace Aero.Flight.Tests;

/// <summary>Lookup lists have no row limit; the dropdown stays quick on a table of 28,000 aircraft.</summary>
public class LongLookupListTests
{
    private static IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> Rows(params (string Code, string Name)[] rows) =>
        [.. rows.Select(r => (IReadOnlyDictionary<string, JsonElement>)new Dictionary<string, JsonElement>
        {
            ["code"] = JsonSerializer.SerializeToElement(r.Code),
            ["name"] = JsonSerializer.SerializeToElement(r.Name),
        })];

    private static IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> Aircraft(int count) =>
        Rows([.. Enumerable.Range(0, count).Select(i => ($"TC{i:D5}", i % 97 == 0 ? $"Owner Warsaw {i}" : $"Registration owner {i}"))]);

    [Fact]
    public void Nothing_typed_lists_every_row()
    {
        Assert.Equal(28_000, CodeSearch.Find(Aircraft(28_000), null).Count);
        Assert.Equal(28_000, CodeSearch.Find(Aircraft(28_000), "  ").Count);
    }

    [Fact]
    public void A_search_returns_more_than_twenty_matches()
    {
        var found = CodeSearch.Find(Aircraft(1_000), "TC00");

        Assert.Equal(1_000, found.Count);
    }

    [Fact]
    public void Matches_are_ranked_exact_code_then_prefix_then_other_and_keep_table_order()
    {
        var rows = Rows(("AAA", "Zeta ZMB airport"), ("ZMBX", "Other"), ("ZMB", "Zeta North"), ("BBB", "Kazmbo"), ("ZMBA", "Another"));

        var found = CodeSearch.Find(rows, "zmb");

        Assert.Equal(["ZMB", "ZMBX", "ZMBA", "AAA", "BBB"], found);
    }

    [Fact]
    public void Labels_are_filled_for_every_returned_code()
    {
        var labels = new Dictionary<string, string>();

        var found = CodeSearch.Find(Rows(("LHR", "Heathrow"), ("LGW", "Gatwick")), "l", labels);

        Assert.Equal(["LHR", "LGW"], found);
        Assert.Equal("LHR — Heathrow", labels["LHR"]);
    }

    [Fact]
    public void Rows_without_a_code_are_left_out()
    {
        var rows = Rows(("", "No code"), ("ZA", "Zeta Air"));

        Assert.Equal(["ZA"], CodeSearch.Find(rows, null));
        Assert.Empty(CodeSearch.Find(rows, "code"));
    }

    [Fact]
    public void Opening_and_typing_on_28000_rows_stays_quick()
    {
        var rows = Aircraft(28_000);
        var first = Stopwatch.StartNew();
        var all = CodeSearch.Find(rows, null);
        first.Stop();

        // Each keystroke after the first reuses the joined row text.
        var keystrokes = new[] { "t", "tc", "tc0", "tc01", "tc012", "war", "warsaw", "owner w" };
        var typing = Stopwatch.StartNew();
        foreach (var text in keystrokes)
            CodeSearch.Find(rows, text);
        typing.Stop();
        var perKeystroke = typing.Elapsed.TotalMilliseconds / keystrokes.Length;

        Assert.Equal(28_000, all.Count);
        // Generous bounds: measured at a few milliseconds on a laptop; this only catches a regression to per-row sorting or per-row JSON work.
        Assert.True(first.ElapsedMilliseconds < 1_500, $"first open took {first.ElapsedMilliseconds} ms");
        Assert.True(perKeystroke < 150, $"a keystroke took {perKeystroke:F1} ms");
        TestContext.Current.SendDiagnosticMessage($"28,000 rows: first open {first.Elapsed.TotalMilliseconds:F1} ms (builds the index), {perKeystroke:F2} ms per keystroke");
    }

    [Theory]
    [InlineData(28_000, 36, 400, 400)]
    [InlineData(3, 36, 400, 108)]
    [InlineData(0, 36, 400, 36)]
    public void The_list_box_is_as_tall_as_its_rows_up_to_the_limit(int rows, int rowHeight, int max, int expected) =>
        Assert.Equal(expected, VirtualCodeListMath.ListHeight(rows, rowHeight, max));

    [Fact]
    public void The_list_starts_on_the_current_value_when_nothing_was_typed()
    {
        string[] results = ["AAA", "BBB", "CCC"];

        Assert.Equal(2, VirtualCodeListMath.StartIndex(results, "ccc", nothingTyped: true));
        Assert.Equal(0, VirtualCodeListMath.StartIndex(results, "CCC", nothingTyped: false));
        Assert.Equal(0, VirtualCodeListMath.StartIndex(results, "ZZZ", nothingTyped: true));
        Assert.Equal(0, VirtualCodeListMath.StartIndex(results, null, nothingTyped: true));
    }

    [Fact]
    public void Opening_a_picker_that_already_has_a_value_is_not_a_search_for_it()
    {
        // The bug: without its own text function, the box text (the code) was searched, so only that aircraft was listed.
        var shown = VirtualCodeListMath.DisplayOf("TC00100", null);

        Assert.Equal("TC00100", shown);
        Assert.Null(CodeSelectFilter.SearchOf(shown, VirtualCodeListMath.DisplayOf("TC00100", null)));
        Assert.Equal(28_000, CodeSearch.Find(Aircraft(28_000), CodeSelectFilter.SearchOf(shown, shown)).Count);
    }

    [Fact]
    public async Task A_list_is_kept_for_at_most_five_seconds_and_a_change_drops_it()
    {
        var clock = new ManualClock();
        var inner = new CountingClient();
        var client = new CachingMetadataClient(inner, clock);

        var a = await client.GetAllAsync("airports", TestContext.Current.CancellationToken);
        var b = await client.GetAllAsync("airports", TestContext.Current.CancellationToken);
        Assert.Same(a, b);
        Assert.Equal(1, inner.Loads);

        await client.GetAllAsync("airlines", TestContext.Current.CancellationToken);
        Assert.Equal(2, inner.Loads);

        clock.Advance(TimeSpan.FromSeconds(4.9));
        await client.GetAllAsync("airports", TestContext.Current.CancellationToken);
        Assert.Equal(2, inner.Loads);

        clock.Advance(TimeSpan.FromSeconds(0.2));
        await client.GetAllAsync("airports", TestContext.Current.CancellationToken);
        Assert.Equal(3, inner.Loads);

        await client.UpdateAsync("airports", "LHR", new Dictionary<string, object?>(), TestContext.Current.CancellationToken);
        await client.GetAllAsync("airports", TestContext.Current.CancellationToken);
        Assert.Equal(4, inner.Loads);
        Assert.Equal(TimeSpan.FromSeconds(5), CachingMetadataClient.MaxAge);
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class CountingClient : IMetadataClient
    {
        public int Loads { get; private set; }

        public Task<IReadOnlyList<IReadOnlyDictionary<string, JsonElement>>> GetAllAsync(string route, CancellationToken ct = default)
        {
            Loads++;
            return Task.FromResult<IReadOnlyList<IReadOnlyDictionary<string, JsonElement>>>([]);
        }

        public Task<MetadataPage> GetPageAsync(string route, int page, int pageSize, string? search, CancellationToken ct = default) => throw new NotSupportedException();

        public Task CreateAsync(string route, IReadOnlyDictionary<string, object?> body, CancellationToken ct = default) => Task.CompletedTask;

        public Task UpdateAsync(string route, string id, IReadOnlyDictionary<string, object?> body, CancellationToken ct = default) => Task.CompletedTask;

        public Task<bool> DeleteAsync(string route, string id, CancellationToken ct = default) => Task.FromResult(true);

        public Task<IReadOnlyList<AuditEntryDto>> GetAuditAsync(string route, string id, CancellationToken ct = default) => throw new NotSupportedException();
    }
}

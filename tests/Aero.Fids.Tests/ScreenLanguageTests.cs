using System.Text.Json;
using Aero.Fids.Application;
using Aero.Fids.Application.Clients;
using Aero.Fids.Application.DisplayClients;
using Aero.Fids.Application.Languages;
using Aero.Fids.Application.Persistence;
using Aero.Fids.Application.ScreenDesigns;
using Aero.Fids.Application.Settings;
using Aero.Fids.Contracts.Requests;
using Aero.Fids.Domain;
using Aero.Fids.Domain.Boards;
using Aero.Fids.Domain.Flights;
using Aero.Fids.Domain.Settings;
using Aero.Shared.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aero.Fids.Tests;

internal static class Languages
{
    public static TenantScreenLanguages Make(
        IEnumerable<ScreenTranslation>? translations = null, string? defaultLanguage = null, LanguageRotation? rotation = null,
        params ScreenLanguage[] more)
    {
        var languages = BuiltInLanguages.All.Select(l => ScreenLanguage.Create(l.Code, l.Name, l.IsRightToLeft))
            .Append(ScreenLanguage.Create("fr", "Français", false)).Concat(more);
        var seeded = BuiltInLanguages.All.SelectMany(l => l.Texts.Select(t => ScreenTranslation.Create(l.Code, t.Key, t.Value)));
        var own = (translations ?? []).ToList();
        return new TenantScreenLanguages(
            languages, seeded.Where(s => !own.Any(o => o.LanguageCode == s.LanguageCode && o.Key == s.Key)).Concat(own),
            defaultLanguage, rotation ?? LanguageRotation.Off);
    }
}

public class ScreenTextsTests
{
    [Fact]
    public void Every_remark_code_has_a_default_text()
    {
        var codes = typeof(RemarkCodes).GetFields().Select(f => (string)f.GetRawConstantValue()!);
        Assert.All(codes, c => Assert.True(ScreenTexts.IsKnown(c), c));
    }

    [Fact]
    public void Keys_are_unique()
        => Assert.Equal(ScreenTexts.All.Count, ScreenTexts.All.Select(t => t.Key).Distinct().Count());

    [Theory]
    [InlineData("ar")]
    public void A_built_in_language_has_every_text_with_the_same_placeholders(string code)
    {
        var language = BuiltInLanguages.All.Single(l => l.Code == code);

        Assert.Equal(ScreenTexts.All.Select(t => t.Key).Order(), language.Texts.Keys.Order());
        Assert.All(ScreenTexts.All, entry => Assert.Equal(
            ScreenTexts.PlaceholdersOf(entry.Default).Order(), ScreenTexts.PlaceholdersOf(language.Texts[entry.Key]).Order()));
        Assert.All(language.Texts.Values, text => Assert.InRange(text.Length, 1, ScreenTexts.MaxLength));
    }

    [Fact]
    public void The_standard_design_asks_only_for_texts_of_the_catalog()
    {
        var script = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src/Fids/Aero.Fids.Web/BaseScreenDesigns/standard/fids-screen.js"));
        var asked = System.Text.RegularExpressions.Regex.Matches(script, @"\b(?:T|para)\('([A-Z0-9_]+)'").Select(m => m.Groups[1].Value)
            .Concat(System.Text.RegularExpressions.Regex.Matches(script, @"'((?:COL|TITLE|EMPTY|FOOT|BELT|GATE|COUNTER|LABEL)_[A-Z0-9_]+)'")
                .Select(m => m.Groups[1].Value))
            .Distinct()
            .ToList();

        Assert.True(asked.Count > 40);
        Assert.All(asked, key => Assert.True(ScreenTexts.IsKnown(key), key));
    }

    [Theory]
    [InlineData("fr", "fr")]
    [InlineData("FR", "fr")]
    [InlineData("fr-CA", "fr")]
    [InlineData("en_GB", "en")]
    [InlineData("ar", "ar")]
    [InlineData("pt-BR", "pt-br")]
    [InlineData("pt", null)]
    [InlineData("de", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void A_code_is_matched_to_a_language_of_the_airport(string? code, string? expected)
        => Assert.Equal(expected, Languages.Make(more: ScreenLanguage.Create("pt-br", "Português", false)).Match(code));

    [Theory]
    [InlineData("de", "de")]
    [InlineData(" PT_br ", "pt-br")]
    [InlineData("german", null)]
    [InlineData("d", null)]
    [InlineData("de;x", null)]
    public void A_language_code_has_one_stored_form(string code, string? expected)
        => Assert.Equal(expected, ScreenLanguage.NormalizeCode(code));

    [Fact]
    public void A_blank_translation_shows_English()
    {
        var languages = Languages.Make([ScreenTranslation.Create("de", "COL_TIME", "Zeit"), ScreenTranslation.Create("de", "COL_GATE", " ")],
            more: ScreenLanguage.Create("de", "Deutsch", false));

        var german = languages.TextsFor("de");

        Assert.Equal(ScreenTexts.All.Count, german.Count);
        Assert.Equal("Zeit", german["COL_TIME"]);
        Assert.Equal("Gate", german["COL_GATE"]);
        Assert.Equal("Flight", german["COL_FLIGHT"]);
    }

    [Fact]
    public void The_airports_own_English_is_what_untranslated_texts_show()
    {
        var languages = Languages.Make(
            [ScreenTranslation.Create("en", "COUNTER_SIDE_TITLE", "Safety"), ScreenTranslation.Create("en", "TROLLEY", "not in the catalog")],
            more: ScreenLanguage.Create("de", "Deutsch", false));

        Assert.Equal("Safety", languages.TextsFor("en")["COUNTER_SIDE_TITLE"]);
        Assert.Equal("Safety", languages.TextsFor("de")["COUNTER_SIDE_TITLE"]);
        Assert.NotEqual("Safety", languages.TextsFor("ar")["COUNTER_SIDE_TITLE"]);
    }

    [Fact]
    public void A_left_out_note_is_empty_and_only_an_optional_text_can_be_left_out()
    {
        var languages = Languages.Make(
        [
            ScreenTranslation.Create("ar", "FOOT_ARRIVALS", "", isHidden: true),
            ScreenTranslation.Create("ar", "COL_TIME", "", isHidden: true),
        ]);

        var arabic = languages.TextsFor("ar");

        Assert.Equal("", arabic["FOOT_ARRIVALS"]);
        Assert.Equal("Time", arabic["COL_TIME"]);
        Assert.NotEqual("", languages.TextsFor("en")["FOOT_ARRIVALS"]);
    }

    [Fact]
    public void A_note_left_out_in_English_is_left_out_where_it_is_not_translated()
    {
        var languages = Languages.Make([ScreenTranslation.Create("en", "FOOT_ARRIVALS", "", isHidden: true)],
            more: ScreenLanguage.Create("de", "Deutsch", false));

        Assert.Equal("", languages.TextsFor("de")["FOOT_ARRIVALS"]);
        Assert.NotEqual("", languages.TextsFor("ar")["FOOT_ARRIVALS"]);
    }
}

public class LanguageRotationTests
{
    private static readonly DateTimeOffset _start = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly LanguageRotation _everyThirty = new(true, ["en", "fr", "ar"], 30);

    [Fact]
    public void Each_language_stays_for_the_interval_and_they_come_round_again()
    {
        var languages = Languages.Make(rotation: _everyThirty);

        string At(int seconds) => languages.CurrentLanguage(_start.AddSeconds(seconds));
        var first = At(0);

        Assert.Equal(first, At(29));
        Assert.Equal(["ar", "en", "fr"], new[] { At(0), At(30), At(60) }.Order());
        Assert.NotEqual(first, At(30));
        Assert.Equal(first, At(90));
    }

    [Fact]
    public void Without_rotation_a_screen_shows_the_default()
    {
        var languages = Languages.Make(defaultLanguage: "fr", rotation: _everyThirty with { Enabled = false });

        Assert.Equal("fr", languages.CurrentLanguage(_start));
        Assert.Equal("fr", languages.CurrentLanguage(_start.AddSeconds(30)));
    }

    [Fact]
    public void A_language_that_is_gone_is_passed_over()
    {
        var languages = Languages.Make(rotation: new(true, ["de", "fr"], 30));

        Assert.Equal("fr", languages.CurrentLanguage(_start));
        Assert.Equal("fr", languages.CurrentLanguage(_start.AddSeconds(30)));
    }

    [Theory]
    [InlineData("ar", null, "ar")]
    [InlineData("ar", "fr", "ar")]
    [InlineData(null, "fr", "fr")]
    [InlineData("de", "fr", "fr")]
    public void A_screen_that_asks_for_a_language_or_whose_client_has_one_keeps_it(string? requested, string? client, string expected)
    {
        var languages = Languages.Make(rotation: _everyThirty);

        foreach (var seconds in new[] { 0, 30, 60 })
        {
            var choice = languages.Resolve(requested, client, _start.AddSeconds(seconds));
            Assert.True(choice.Pinned);
            Assert.Equal(expected, choice.Language);
        }
    }

    [Fact]
    public void A_screen_that_asks_for_nothing_gets_the_current_language_with_its_direction_and_texts()
    {
        var languages = Languages.Make(rotation: new(true, ["ar"], 30));

        var choice = languages.Resolve(null, null, _start);

        Assert.False(choice.Pinned);
        Assert.True(choice.RightToLeft);
        Assert.Equal("المغادرة", choice.Texts["TITLE_DEPARTURES"]);
    }
}

public class ScreenLanguageServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Fixture : IDisposable
    {
        public Fixture()
        {
            var store = new FakeFidsTenantStore();
            Db = Factory.Create(InMemoryFidsFactory.ConnectionString);
            var tenant = new TenantContext(store);
            tenant.Set(store.FindAsync(FakeFidsTenantStore.TenantId, CancellationToken.None).Result!);
            Registry = new ScreenLanguageRegistry(Factory, store);
            Service = new ScreenLanguageService(Db, tenant, Registry);
            Settings = new SettingsService(Db, new TenantTimeZones(), tenant, Registry);
            DisplayClients = new DisplayClientService(Db, new DisplayClientRegistry(Factory, store), tenant, new SilentNotifier());
        }

        public InMemoryFidsFactory Factory { get; } = new();
        public IFidsDbContext Db { get; }
        public ScreenLanguageRegistry Registry { get; }
        public ScreenLanguageService Service { get; }
        public SettingsService Settings { get; }
        public DisplayClientService DisplayClients { get; }

        // The built-in languages, plus French as the admin's own second language (the airport ships English and Arabic only).
        public async Task<int> SeedAsync(bool french = true)
        {
            var added = await ScreenLanguageSeeder.SeedAsync(Db, Ct);
            if (french && !(await Service.ListAsync(Ct)).Any(l => l.Code == "fr"))
            {
                await Service.CreateAsync("fr", "Français", false, Ct);
                await Service.SaveTranslationsAsync("fr", [new("COL_TIME", "Heure"), new("DELAYED", "En retard {time}")], Ct);
            }
            return added;
        }

        public Task<TenantScreenLanguages> ScreensAsync() => Registry.GetAsync(FakeFidsTenantStore.TenantId, Ct);

        public void Dispose() => Db.Dispose();
    }

    private sealed class SilentNotifier : IScreenDesignNotifier
    {
        public Task DesignsChangedAsync(string tenantId, CancellationToken ct) => Task.CompletedTask;
    }

    private static DisplayClientRequest Client(string? language) =>
        new("DEP-1", DisplayClientTypes.DepartureFlightList, null, null, Language: language);

    [Fact]
    public async Task A_new_database_gets_English_and_Arabic()
    {
        using var f = new Fixture();
        await f.SeedAsync(french: false);

        var languages = await f.Service.ListAsync(Ct);

        Assert.Equal("en", languages[0].Code);
        Assert.Equal(["ar", "en"], languages.Select(l => l.Code).Order());
        Assert.All(languages, l => Assert.Equal(0, l.Untranslated));
        Assert.True(languages.Single(l => l.Code == "ar").IsRightToLeft);
        Assert.Equal("المغادرة", (await f.ScreensAsync()).TextsFor("ar")["TITLE_DEPARTURES"]);
    }

    [Fact]
    public async Task Seeding_again_keeps_what_the_admin_changed_or_removed()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        await f.Service.SaveTranslationsAsync("fr", [new("COL_TIME", "Temps"), new("COL_GATE", "")], Ct);
        await f.Service.DeleteAsync("ar", Ct);

        Assert.Equal(0, await f.SeedAsync());

        var french = (await f.ScreensAsync()).TextsFor("fr");
        Assert.Equal("Temps", french["COL_TIME"]);
        Assert.Equal("Gate", french["COL_GATE"]);
        Assert.DoesNotContain(await f.Service.ListAsync(Ct), l => l.Code == "ar");
    }

    [Fact]
    public async Task A_new_language_starts_untranslated_and_shows_English()
    {
        using var f = new Fixture();
        await f.SeedAsync();

        Assert.Equal("de", await f.Service.CreateAsync(" DE ", "Deutsch", false, Ct));

        Assert.Equal(ScreenTexts.All.Count, (await f.Service.ListAsync(Ct)).Single(l => l.Code == "de").Untranslated);
        Assert.Equal("Departures", (await f.ScreensAsync()).TextsFor("de")["TITLE_DEPARTURES"]);

        await f.Service.SaveTranslationsAsync("de", [new("TITLE_DEPARTURES", " Abflug "), new("FOOT_ARRIVALS", "", IsHidden: true)], Ct);

        Assert.Equal(ScreenTexts.All.Count - 2, (await f.Service.ListAsync(Ct)).Single(l => l.Code == "de").Untranslated);
        var german = (await f.ScreensAsync()).TextsFor("de");
        Assert.Equal("Abflug", german["TITLE_DEPARTURES"]);
        Assert.Equal("", german["FOOT_ARRIVALS"]);
        var rows = await f.Service.GetTranslationsAsync("de", Ct);
        Assert.Equal("Departures", rows.Single(r => r.Key == "TITLE_DEPARTURES").English);
        Assert.True(rows.Single(r => r.Key == "COL_TIME").IsUntranslated);
    }

    [Theory]
    [InlineData("fr", "French again")]
    [InlineData("deutsch", "Deutsch")]
    [InlineData("de", " ")]
    public async Task A_language_needs_a_new_code_and_a_name(string code, string name)
    {
        using var f = new Fixture();
        await f.SeedAsync();

        await Assert.ThrowsAsync<FidsValidationException>(() => f.Service.CreateAsync(code, name, false, Ct));
    }

    [Fact]
    public async Task A_translation_with_an_unknown_placeholder_saves_nothing()
    {
        using var f = new Fixture();
        await f.SeedAsync();

        var ex = await Assert.ThrowsAsync<FidsValidationException>(() =>
            f.Service.SaveTranslationsAsync("fr", [new("COL_TIME", "Temps"), new("DELAYED", "En retard {heure}")], Ct));

        Assert.Contains("{heure}", ex.Message);
        await f.Service.UpdateAsync("fr", "Français", false, Ct);
        Assert.Equal("Heure", (await f.ScreensAsync()).TextsFor("fr")["COL_TIME"]);
    }

    [Fact]
    public async Task A_language_in_use_and_English_cannot_be_removed()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        await f.Settings.SetDefaultLanguageAsync("fr", Ct);
        await f.DisplayClients.CreateAsync(Client("ar"), Ct);

        await Assert.ThrowsAsync<FidsValidationException>(() => f.Service.DeleteAsync("en", Ct));
        await Assert.ThrowsAsync<FidsValidationException>(() => f.Service.DeleteAsync("fr", Ct));
        await Assert.ThrowsAsync<FidsValidationException>(() => f.Service.DeleteAsync("ar", Ct));
    }

    [Fact]
    public async Task A_display_client_and_the_default_accept_a_language_the_admin_added()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        await Assert.ThrowsAsync<FidsValidationException>(() => f.Settings.SetDefaultLanguageAsync("de", Ct));
        await Assert.ThrowsAsync<FidsValidationException>(() => f.DisplayClients.CreateAsync(Client("de"), Ct));

        await f.Service.CreateAsync("de", "Deutsch", false, Ct);
        await f.Settings.SetDefaultLanguageAsync("DE", Ct);
        var client = await f.DisplayClients.CreateAsync(Client("de"), Ct);

        Assert.Equal("de", await f.Settings.GetDefaultLanguageAsync(Ct));
        Assert.Equal("de", client.Language);
        Assert.Equal("de", (await f.ScreensAsync()).CurrentLanguage(DateTimeOffset.UtcNow));
    }

    [Theory]
    [InlineData(true, 9, "en", "fr")]
    [InlineData(true, 3601, "en", "fr")]
    [InlineData(true, 30, "en", "en")]
    [InlineData(true, 30, "en", "de")]
    public async Task Rotation_needs_two_languages_and_a_sensible_interval(bool enabled, int seconds, string first, string second)
    {
        using var f = new Fixture();
        await f.SeedAsync();

        await Assert.ThrowsAsync<FidsValidationException>(() =>
            f.Settings.SetLanguageRotationAsync(new(enabled, [first, second], seconds), Ct));
    }

    [Fact]
    public async Task Saved_rotation_reaches_the_screens()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        _ = await f.ScreensAsync();

        await f.Settings.SetLanguageRotationAsync(new(true, ["fr", "ar"], 20), Ct);

        var saved = await f.Settings.GetLanguageRotationAsync(Ct);
        Assert.Equal((true, 20), (saved.Enabled, saved.Seconds));
        Assert.Equal(["fr", "ar"], saved.Languages);
        var screens = await f.ScreensAsync();
        var start = DateTimeOffset.FromUnixTimeSeconds(0);
        Assert.Equal(["fr", "ar", "fr"], new[] { 0, 20, 40 }.Select(s => screens.CurrentLanguage(start.AddSeconds(s))));
    }

    private sealed class Publisher : ILanguagePublisher
    {
        // What was sent, in order: the texts, or the language.
        public List<object> Sent { get; } = [];

        public IEnumerable<LanguageTexts> Texts => Sent.OfType<LanguageTexts>();

        public IEnumerable<string> Switches => Sent.OfType<LanguageChange>().Select(c => c.Language);

        public Task PublishTextsAsync(string tenantId, LanguageTexts texts, CancellationToken ct)
        {
            Sent.Add(texts);
            return Task.CompletedTask;
        }

        public Task PublishLanguageAsync(string tenantId, LanguageChange change, CancellationToken ct)
        {
            Sent.Add(change);
            return Task.CompletedTask;
        }
    }

    // A screen connects the way the hub does it: it is given the texts and then counts as connected.
    private static async Task<(LanguageRotator Rotator, Publisher Sent, FakeClock Clock, TenantScreenLanguages Given)> ConnectedScreenAsync(Fixture f)
    {
        var clients = new ConnectedClientsRegistry();
        var publisher = new Publisher();
        var clock = new FakeClock(DateTimeOffset.FromUnixTimeSeconds(0));
        var rotator = new LanguageRotator(clients, f.Registry, publisher, clock, NullLogger<LanguageRotator>.Instance);
        var given = await f.ScreensAsync();
        clients.Register("screen", new(FakeFidsTenantStore.TenantId, "A", "Gate", null, null, null, clock.GetUtcNow()));
        rotator.ScreenConnected(FakeFidsTenantStore.TenantId, given);
        return (rotator, publisher, clock, given);
    }

    [Fact]
    public async Task A_screen_that_connects_is_given_every_language_with_its_direction()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        var (rotator, sent, _, given) = await ConnectedScreenAsync(f);

        var all = given.AllTexts.Languages;

        Assert.Equal(["ar", "en", "fr"], all.Keys);
        Assert.True(all["ar"].RightToLeft);
        Assert.False(all["fr"].RightToLeft);
        Assert.All(all.Values, language => Assert.Equal(ScreenTexts.All.Count, language.Texts.Count));
        Assert.Equal("Heure", all["fr"].Texts["COL_TIME"]);

        await rotator.TickAsync(Ct);
        Assert.Empty(sent.Sent);
    }

    [Fact]
    public async Task A_switch_sends_only_the_language_code()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        await f.Settings.SetLanguageRotationAsync(new(true, ["en", "fr"], 30), Ct);
        var (rotator, sent, clock, _) = await ConnectedScreenAsync(f);

        clock.Advance(TimeSpan.FromSeconds(29));
        await rotator.TickAsync(Ct);
        Assert.Empty(sent.Sent);

        clock.Advance(TimeSpan.FromSeconds(1));
        await rotator.TickAsync(Ct);

        var change = Assert.IsType<LanguageChange>(Assert.Single(sent.Sent));
        Assert.Equal("{\"language\":\"fr\"}", JsonSerializer.Serialize(change, JsonSerializerOptions.Web));
    }

    [Fact]
    public async Task Changed_wording_or_languages_send_the_texts_again()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        var (rotator, sent, _, _) = await ConnectedScreenAsync(f);

        await f.Service.SaveTranslationsAsync("fr", [new("COL_TIME", "Temps")], Ct);
        await rotator.TickAsync(Ct);
        Assert.Equal("Temps", sent.Texts.Last().Languages["fr"].Texts["COL_TIME"]);

        await f.Service.SaveTranslationsAsync("en", [new("FOOT_ARRIVALS", "", IsHidden: true)], Ct);
        await rotator.TickAsync(Ct);
        Assert.Equal("", sent.Texts.Last().Languages["en"].Texts["FOOT_ARRIVALS"]);

        await f.Service.CreateAsync("de", "Deutsch", false, Ct);
        await rotator.TickAsync(Ct);
        Assert.Contains("de", sent.Texts.Last().Languages.Keys);

        await f.Service.UpdateAsync("de", "Deutsch", true, Ct);
        await rotator.TickAsync(Ct);
        Assert.True(sent.Texts.Last().Languages["de"].RightToLeft);

        await f.Service.DeleteAsync("de", Ct);
        await rotator.TickAsync(Ct);
        Assert.DoesNotContain("de", sent.Texts.Last().Languages.Keys);

        Assert.Equal(5, sent.Texts.Count());
        Assert.Empty(sent.Switches);
    }

    [Fact]
    public async Task A_setting_that_words_nothing_differently_sends_no_texts()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        var (rotator, sent, _, _) = await ConnectedScreenAsync(f);

        await f.Settings.SetDefaultLanguageAsync("fr", Ct);
        await rotator.TickAsync(Ct);
        await f.Settings.SetLanguageRotationAsync(new(true, ["ar", "en"], 30), Ct);
        await rotator.TickAsync(Ct);
        // Turned off, the screens go back to the default.
        await f.Settings.SetLanguageRotationAsync(new(false, ["ar", "en"], 30), Ct);
        await rotator.TickAsync(Ct);

        Assert.Empty(sent.Texts);
        Assert.Equal(["fr", "ar", "fr"], sent.Switches);
    }

    [Fact]
    public async Task A_new_language_reaches_the_screens_before_the_switch_to_it()
    {
        using var f = new Fixture();
        await f.SeedAsync();
        var (rotator, sent, _, _) = await ConnectedScreenAsync(f);

        await f.Service.CreateAsync("de", "Deutsch", false, Ct);
        await f.Settings.SetDefaultLanguageAsync("de", Ct);
        await rotator.TickAsync(Ct);

        Assert.Equal([typeof(LanguageTexts), typeof(LanguageChange)], sent.Sent.Select(s => s.GetType()));
    }
}

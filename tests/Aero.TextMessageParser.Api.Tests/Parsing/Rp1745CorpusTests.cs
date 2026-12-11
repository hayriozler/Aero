using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Parsers.Messages;
using Aero.TextMessageParser.Application.Parsers.Messages.Bcms;
using Aero.TextMessageParser.Application.Parsers.Messages.Bsms;
using Aero.TextMessageParser.Application.Services;
using Aero.TextMessageParser.Domain.Extensions;
using System.Net;
using System.Text;

namespace Aero.TextMessageParser.Api.Tests.Parsing;

public class Rp1745CorpusTests
{
    private static readonly string _dir = Path.Combine(AppContext.BaseDirectory, "TestData", "Rp1745");

    // Files 01-12 are RP1745 conformant (expected: accepted), 13-20 are deliberately malformed (expected: rejected).
    private static bool ExpectedValid(string file) => int.Parse(file[..2]) <= 12;

    // Known deviations from the expected result (see report). The test records them but does not fail on them.
    private static readonly Dictionary<string, string> _knownGaps = new()
    {
        ["12_bpm_unsupported_type"] = "BPM is an RP1745 message type but no parser is registered",
        ["19_bad_wrong_order"] = "Element order is not enforced",
    };

    public static IEnumerable<TheoryDataRow<string>> Files() =>
        Directory.GetFiles(_dir, "*.txt").OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => new TheoryDataRow<string>(Path.GetFileNameWithoutExtension(f)));

    internal static (bool ok, string detail) Parse(string raw)
    {
        if (!raw.TryGetMessageIdentifier(out var header, out _)) return (false, "header/footer unreadable");
        var map = ElementMapFactory.Create();
        using var db = TestDbContextFactory.Create();
        var msg = TextMessages.From(raw);
        object? parsed;
        try
        {
            parsed = header.RoutingKey switch
            {
                "BSM" => new BsmParser(map).ProcessMessage(msg, db),
                "BSMCHG" => new BsmChgParser(map).ProcessMessage(msg, db),
                "BSMDEL" => new BsmDelParser(map).ProcessMessage(msg, db),
                "BUM" => new BumParser(map).ProcessMessage(msg, db),
                "BCMFOM" => new BcmFomParser(map).ProcessMessage(msg, db),
                "BCMFCM" => new BcmFcmParser(map).ProcessMessage(msg, db),
                "BCMDBM" => new BcmDbmParser(map).ProcessMessage(msg, db),
                _ => throw new NotSupportedException($"no parser for routing key '{header.RoutingKey}'")
            };
        }
        catch (Exception ex) { return (false, "EXCEPTION " + ex.GetType().Name + ": " + ex.Message); }
        var errs = db.MessageErrors.Local.Select(e => $"{e.ErrorCode}: {e.ErrorDescription}")
            .Concat(db.ElementErrors.Local.Select(e => $"{e.ErrorCode}: {e.ErrorDescription}")).ToList();
        return (parsed is not null, string.Join("; ", errs));
    }

    [Theory(DisplayName = "RP1745 corpus: intake endpoint and parser agree with the expected verdict")]
    [MemberData(nameof(Files))]
    public async Task Corpus_message(string name)
    {
        var raw = File.ReadAllText(Path.Combine(_dir, name + ".txt"));
        var expected = ExpectedValid(name);

        using var factory = new ApiFactory(removeProcessingService: true);
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/textmessages", new { message = raw }, TestContext.Current.CancellationToken);
        var intake = response.StatusCode == HttpStatusCode.Accepted;
        var (parsed, detail) = intake ? Parse(raw) : (false, "rejected at intake");
        var actual = intake && parsed;

        var line = $"{name}\texpected={(expected ? "ACCEPT" : "REJECT")}\tintake={(int)response.StatusCode}\tparse={(parsed ? "OK" : "FAIL")}\tactual={(actual ? "ACCEPT" : "REJECT")}\t{(actual == expected ? "MATCH" : "MISMATCH")}\t{detail}";
        TestContext.Current.SendDiagnosticMessage(line);
        File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "rp1745-corpus-results.tsv"), line + Environment.NewLine, Encoding.UTF8);

        if (_knownGaps.TryGetValue(name, out var gap))
        {
            Check.True(actual != expected, $"Known gap ({gap}) no longer reproduces; remove it from _knownGaps. Detail: {detail}");
            return;
        }
        Check.Equal(expected, actual, $"{name}: {detail}");
    }
}

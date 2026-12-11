using Aero.TextMessageParser.Api.Tests.Infrastructure;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Parsing;

public class Rp1745ProbeTests
{
    private const string _v = ".V/1LLHR";
    private const string _f = ".F/BA123/10DEC/LAX/Y";
    private const string _n = ".N/0125123456002";
    private const string _p = ".P/SMITH/JOHN";

    // (name, message, conformant per RP1745 => should be accepted)
    public static IEnumerable<TheoryDataRow<string, string, bool>> Probes() =>
    [
        new("31FEB_date_not_real", BsmText(_v, ".F/BA123/31FEB/LAX/Y", _n, _p), false),
        new("lowercase_airport", BsmText(_v, ".F/BA123/10DEC/lax/Y", _n, _p), false),
        new("lowercase_source_airport", BsmText(".V/1Llhr", _f, _n, _p), false),
        new("surname_apostrophe", BsmText(_v, _f, _n, ".P/O'BRIEN/PAT"), true),
        new("surname_hyphen", BsmText(_v, _f, _n, ".P/SMITH-JONES/ANNE"), true),
        new("missing_F_in_BSM", BsmText(_v, _n, _p), false),
        new("missing_P_in_BSM", BsmText(_v, _f, _n), true),
        new("duplicate_H", BsmText(_v, _f, _n, _p, ".H/T1/B12", ".H/T2/B13"), false),
        new("wrong_order_N_before_F", BsmText(_v, _n, _f, _p), false),
        new("F_before_I_any_order", BsmText(_v, _f, ".I/AF1234/09DEC/CDG/Y", _n, _p), true),
        new("P_after_S_W_accepted", BsmText(_v, _f, _n, ".S/Y", ".W/K/001/20", _p), true),
        new("bpm_valid", Build("BPM", null, "\n", _v, _f, _n, _p), true),
        new("feb29_accepted", BsmText(_v, ".F/BA123/29FEB/LAX/Y", _n, _p), true),
        new("30FEB_rejected", BsmText(_v, ".F/BA123/30FEB/LAX/Y", _n, _p), false),
        new("31APR_rejected", BsmText(_v, ".F/BA123/31APR/LAX/Y", _n, _p), false),
        new("malformed_H_nonessential", BsmText(_v, _f, _n, _p, ".H/T1/B12!!"), false),
        new("malformed_W_dims", BsmText(_v, _f, _n, _p, ".W/K/001/20/CM/ABC"), false),
        new("duplicate_V", BsmText(_v, _v, _f, _n, _p), false),
        new("indented_lines", BsmText(_v, " " + _f, _n, _p), false),
        new("trailing_space_lines", BsmText(_v + " ", _f, _n, _p), false),
        new("unknown_second_line", "BSM\nXYZ\n" + string.Join("\n", _v, _f, _n, _p) + "\nENDBSM", false),
        new("bsm_without_F_dest_empty", BsmText(_v, ".F/BA123/10DEC", _n, _p), false),
        new("bag_tag_consecutive_000", BsmText(_v, _f, ".N/0125123456000", _p), false),
        new("end_line_with_trailing_text", BsmText(_v, _f, _n, _p) + " ", false),
        new("empty_N_element_value", BsmText(_v, _f, ".N/", _p), false),
        new("flight_with_operational_suffix", BsmText(_v, ".F/BA123A/10DEC/LAX/Y", _n, _p), true),
        new("bum_without_F", Build("BUM", null, "\n", _v, _n), false),
        new("bum_with_H", Build("BUM", null, "\n", _v, _f, _n, ".H/T1/B12"), false),
        new("bum_with_W", Build("BUM", null, "\n", _v, _f, _n, ".W/K/001/20"), false),
        new("bum_with_T", Build("BUM", null, "\n", _v, _f, _n, ".T/PRT1"), false),
        new("bcm_fom_with_extra_N", Build("BCM", "FOM", "\n", _v, ".F/BA123/10DEC/LAX", _n), false),
        new("bsm_chg_dest_missing_in_chg", ChgText(_v, ".F/BA123/10DEC", _n, _p), false),
    ];

    [Theory(DisplayName = "RP1745 probes: targeted conformance checks on single rules")]
    [MemberData(nameof(Probes))]
    public void Probe(string name, string raw, bool conformant)
    {
        var (ok, detail) = Rp1745CorpusTests.Parse(raw);
        var line = $"PROBE {name}\tshouldAccept={conformant}\tactualAccept={ok}\t{(ok == conformant ? "MATCH" : "MISMATCH")}\t{detail}";
        TestContext.Current.SendDiagnosticMessage(line);
        File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "rp1745-probe-results.tsv"), line + Environment.NewLine);
        Check.Equal(conformant, ok, $"{name}: {detail}");
    }
}

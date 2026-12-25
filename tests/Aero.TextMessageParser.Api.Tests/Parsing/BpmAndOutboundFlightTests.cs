using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Application.Dtos;
using Aero.TextMessageParser.Application.Parsers.Messages.Bsms;
using Aero.TextMessageParser.Application.Services;
using static Aero.TextMessageParser.Api.Tests.Infrastructure.SampleMessages;

namespace Aero.TextMessageParser.Api.Tests.Parsing;

public class BpmAndOutboundFlightTests
{
    private const string _dep = ".V/1LLHR";
    private const string _xfer = ".V/1TFRA";
    private const string _term = ".V/1XPIT";
    private const string _flightOut = ".F/BA123/10DEC/LAX/Y";
    private const string _flightIn = ".I/US817/05DEC/FRA/J";
    private const string _tag = ".N/0125123456001";

    private static string Errors(Aero.TextMessageParser.Infrastructure.Persistence.TextMessageParserDbContext db)
        => string.Join("; ", db.ParsedMessageErrors.Local.Select(e => e.ErrorCode + " " + e.ErrorDescription)
            .Concat(db.ParsedElementErrors.Local.Select(e => e.ErrorCode + " " + e.ErrorDescription)));

    private static (DepartureBagDto? dto, string errors) Bpm(params string[] body)
    {
        using var db = TestDbContextFactory.Create();
        var dto = new BpmParser(ElementMapFactory.Create()).ProcessMessage(TextMessages.From(Build("BPM", null, NativeNewLine, body)), db);
        return (dto, Errors(db));
    }

    // ---- BPM (RP1745 section 5) ----

    [Fact(DisplayName = "Spec 5.5: BPM .J, .U, .B and .Q are parsed and mapped")]
    [Trait("Kind", "Spec")]
    public void Bpm_maps_j_u_b_q()
    {
        var (dto, errors) = Bpm(_dep, ".K/3D2C08", ".J/R/50377/T4103/23JAN/183533L/T4C3", ".F/BA111/23JAN/SIN/F",
            ".U/AVE1234BA//M/F/SIN/Y/QF6/24JAN/SYD", ".N/0125064717001", ".Q/006", ".B/NAL/0125068219001");
        Check.True(dto is not null, errors);
        var u = dto!.LoadUnits!.Single();
        Check.Equal("R", dto.ProcessingInfo!.SecondaryCode, "J secondary code");
        Check.Equal("50377", dto.ProcessingInfo.AgentId, "J agent");
        Check.Equal("183533L", dto.ProcessingInfo.Time, "J time");
        Check.Equal("T4C3", dto.ProcessingInfo.ReadLocation, "J read location");
        Check.Equal("006", dto.LoadSequenceNumbers!.Single(), "Q");
        Check.Equal("AVE1234BA", u.StowageDeviceId, "U device");
        Check.Equal("SIN", u.Destination, "U dest");
        Check.Equal("SYD", u.ConnectionDestination, "U conn dest");
        var b = dto.Irregularities!.Single();
        Check.Equal("NAL", b.StatusCode, "B status");
        Check.Equal("0125068219", b.TagNumber, "B tag");
        Check.Equal("001", b.ConsecutiveTags, "B count");
    }

    [Fact(DisplayName = "Spec 5.7.5: BPM with .U and bags but no .Q is rejected")]
    [Trait("Kind", "Spec")]
    public void Bpm_u_without_q_rejected()
    {
        var (dto, errors) = Bpm(_dep, _flightOut, ".U/AVE1234BA//M/F/SIN", _tag);
        Check.True(dto is null, "BPM with .U and no .Q must be rejected.");
        Check.True(errors.Contains("Q_01"), errors);
    }

    [Fact(DisplayName = "Spec 5.7.5: BPM with .U and .Q is accepted")]
    [Trait("Kind", "Spec")]
    public void Bpm_u_with_q_accepted()
        => Check.True(Bpm(_dep, _flightOut, ".U/AVE1234BA//M/F/SIN", _tag, ".Q/006").dto is not null, "Valid BPM.");

    [Fact(DisplayName = "Spec 5.7.4: BPM without .N, .B or .U is rejected")]
    [Trait("Kind", "Spec")]
    public void Bpm_needs_bag_details()
        => Check.True(Bpm(_dep, _flightOut, ".P/SMITH/JOHN").dto is null, "BPM needs .N or .B.");

    [Fact(DisplayName = "Spec 5.9.4: BPM container move with only .U elements is accepted")]
    [Trait("Kind", "Spec")]
    public void Bpm_container_move_accepted()
        => Check.True(Bpm(".V/1TIAD", ".F/UA259/10JUL/IAD/J", ".U/AKE6654UA", ".U/AKE9898LH").dto is not null, "Spec example 5.9.4.");

    [Fact(DisplayName = "Spec 5.7.2: BPM .F is conditional (ground tracking without .F is accepted)")]
    [Trait("Kind", "Spec")]
    public void Bpm_f_is_conditional()
        => Check.True(Bpm(_dep, _tag).dto is not null, ".F is optional for ground tracking.");

    [Fact(DisplayName = "Spec 5.6: BPM .F, .U, .N, .Q groups repeat for multi-sector flights")]
    [Trait("Kind", "Spec")]
    public void Bpm_multi_sector()
    {
        var (dto, errors) = Bpm(".V/1LFRA", ".F/QF005/21FEB/BKK", ".U/AKE1234QF//X/F/BKK", ".N/0081987654001", ".Q/006",
            ".F/QF005/21FEB/SIN", ".U/AKE1234QF//X/F/SIN", ".N/0081767676001", ".Q/026");
        Check.True(dto is not null, errors);
        Check.Equal(2, dto!.LoadUnits!.Count, "two load units");
        Check.Equal(2, dto.BagTags.Count, "two bag tags");
    }

    [Theory(DisplayName = "Spec 5.5: BPM has no .D, .G, .H or .T")]
    [Trait("Kind", "Spec")]
    [InlineData(".T/PRT1")]
    [InlineData(".H/T1/B12")]
    [InlineData(".G/HOTEL")]
    [InlineData(".D/HOME/10DEC/0800")]
    public void Bpm_rejects_bsm_only_elements(string extra)
        => Check.True(Bpm(_dep, _flightOut, _tag, extra).dto is null, "BPM must reject " + extra[..2]);

    [Fact(DisplayName = "Spec 5.5: BPM .J must come before .F")]
    [Trait("Kind", "Spec")]
    public void Bpm_j_order()
        => Check.True(Bpm(_dep, _flightOut, ".J/R/50377/T4103/23JAN/183533L/T4C3", _tag).dto is null, ".J after .F is out of order.");

    [Fact(DisplayName = "Spec 5.8: BPM .J with an invalid secondary code and .B with an invalid status are rejected")]
    [Trait("Kind", "Spec")]
    public void Bpm_invalid_j_and_b()
    {
        Check.True(Bpm(_dep, ".J/Z/50377/T4103/23JAN/183533L/T4C3", _flightOut, _tag).dto is null, "J secondary code Z.");
        Check.True(Bpm(_dep, _flightOut, ".B/XXX/0125068219001").dto is null, "B status XXX.");
    }

    [Fact(DisplayName = "Spec 5.9.7: BPM .J with empty agent id is accepted")]
    [Trait("Kind", "Spec")]
    public void Bpm_j_empty_agent()
        => Check.True(Bpm(_dep, ".J/S//120D32/02APR/154559L/B2/R1", ".F/BA117/02APR/SEL/J", _tag, ".P/1MASON/R").dto is not null, "Spec example 5.9.7.");

    // ---- BSM / CHG / DEL .F rule (RP1745 4.5, 4.7.3, 4.8) ----

    private static bool Accepts(string kind, params string[] body)
    {
        using var db = TestDbContextFactory.Create();
        var map = ElementMapFactory.Create();
        var msg = TextMessages.From(kind switch { "BSM" => BsmText(body), "CHG" => ChgText(body), _ => DelText(body) });
        return kind switch
        {
            "BSM" => new BsmParser(map).ProcessMessage(msg, db) is not null,
            "CHG" => new BsmChgParser(map).ProcessMessage(msg, db) is not null,
            _ => new BsmDelParser(map).ProcessMessage(msg, db) is not null,
        };
    }

    [Theory(DisplayName = "Spec 4.7.3: departure (source L) and transfer (source T) bags without .F are rejected")]
    [Trait("Kind", "Spec")]
    [InlineData("BSM", _dep)]
    [InlineData("BSM", _xfer)]
    [InlineData("CHG", _dep)]
    [InlineData("CHG", _xfer)]
    [InlineData("DEL", _dep)]
    [InlineData("DEL", _xfer)]
    public void Departure_and_transfer_require_f(string kind, string v)
        => Check.True(!Accepts(kind, v, _flightIn, _tag), $"{kind} {v} without .F must be rejected.");

    [Theory(DisplayName = "Spec 4.7.3: terminating bags (source X) with .I and no .F are accepted")]
    [Trait("Kind", "Spec")]
    [InlineData("BSM")]
    [InlineData("CHG")]
    [InlineData("DEL")]
    public void Terminating_without_f_accepted(string kind)
        => Check.True(Accepts(kind, _term, _flightIn, _tag), $"Terminating {kind} without .F is valid.");

    [Theory(DisplayName = "Spec 4.8: terminating bags without .I are rejected")]
    [Trait("Kind", "Spec")]
    [InlineData("BSM")]
    [InlineData("CHG")]
    [InlineData("DEL")]
    public void Terminating_requires_i(string kind)
        => Check.True(!Accepts(kind, _term, _tag), $"Terminating {kind} without .I must be rejected.");

    [Theory(DisplayName = "Spec 4.7.3: departure and transfer bags with .F are still accepted")]
    [Trait("Kind", "Spec")]
    [InlineData("BSM", _dep)]
    [InlineData("BSM", _xfer)]
    [InlineData("CHG", _dep)]
    [InlineData("DEL", _xfer)]
    public void Departure_and_transfer_with_f_accepted(string kind, string v)
        => Check.True(Accepts(kind, v, _flightOut, _tag), $"{kind} {v} with .F is valid.");
}

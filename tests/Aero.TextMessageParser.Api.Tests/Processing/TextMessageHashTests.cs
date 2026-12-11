using Aero.TextMessageParser.Api.Tests.Infrastructure;
using Aero.TextMessageParser.Domain;

namespace Aero.TextMessageParser.Api.Tests.Processing;

public class TextMessageHashTests
{
    private const string _bsm = "BSM\n.V/7LFRA\n.F/LH400/12NOV/JFK/Y\n.N/0220123456001\n.P/DOE/JOHN\nENDBSM";

    [Theory(DisplayName = "Hash: line endings, runs of spaces, trailing spaces and blank lines do not change the hash")]
    [InlineData("BSM\r\n.V/7LFRA\r\n.F/LH400/12NOV/JFK/Y\r\n.N/0220123456001\r\n.P/DOE/JOHN\r\nENDBSM")]
    [InlineData("BSM\r.V/7LFRA\r.F/LH400/12NOV/JFK/Y\r.N/0220123456001\r.P/DOE/JOHN\rENDBSM")]
    [InlineData("  BSM  \n\n.V/7LFRA\t\n.F/LH400/12NOV/JFK/Y   \n.N/0220123456001\n\n.P/DOE/JOHN  \nENDBSM\n\n")]
    [InlineData("BSM\n.V/7LFRA\n.F/LH400/12NOV/JFK/Y\n.N/0220123456001\n.P/DOE/JOHN  \n   ENDBSM")]
    public void Equivalent_texts_have_the_same_hash(string variant)
        => Check.Equal(TextMessageHash.Compute(_bsm, "BSM"), TextMessageHash.Compute(variant, "BSM"), "Normalised text must be equal.");

    [Fact(DisplayName = "Hash: a collapsed space inside a line is normalised, a changed value is not")]
    public void Spaces_inside_a_line_collapse_but_values_count()
    {
        Check.Equal(TextMessageHash.Compute("BSM\n.P/DOE JOHN\nENDBSM", "BSM"), TextMessageHash.Compute("BSM\n.P/DOE    JOHN\nENDBSM", "BSM"), "Spaces collapse.");
        Check.True(TextMessageHash.Compute(_bsm, "BSM") != TextMessageHash.Compute(_bsm.Replace("0220123456001", "0220123457001"), "BSM"), "A different bag tag is a different message.");
    }

    [Fact(DisplayName = "Hash: with a transport envelope only the body from the message identifier to the END line is hashed")]
    public void Envelope_is_not_part_of_the_hash()
    {
        var wrapped = "\u0001QD LHRXXXX\n.FRAXXXX 101200\n" + _bsm + "\n\u0003";
        Check.Equal(TextMessageHash.Compute(_bsm, "BSM"), TextMessageHash.Compute(wrapped, "BSM"), "Envelope lines before BSM and after ENDBSM are ignored.");
    }

    [Fact(DisplayName = "Hash: a hex SHA-256 of 64 characters, and the message carries it with its type")]
    public void Message_carries_hash_and_type()
    {
        var message = TextMessages.From(_bsm);
        Check.Equal(TextMessageHash.HexLength, message.TextHash.Length, "SHA-256 as hex.");
        Check.Equal("BSM", message.MessageType, "Message type is the routing key.");
    }
}

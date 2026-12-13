using Aero.Scanner.Application.Validators;
using Aero.Scanner.Contracts.Requests;

namespace Aero.Scanner.Tests;

public class BagTagValidationTests
{
    [Theory(DisplayName = "A bag tag is ten digits with a Luhn check digit")]
    [InlineData("0000000018", true)]
    [InlineData("2351234568", true)]
    [InlineData("2351234565", false)]   // wrong check digit
    [InlineData("000000018", false)]    // nine characters
    [InlineData("00000000018", false)]  // eleven characters
    [InlineData("TK00000018", false)]   // letters
    [InlineData("", false)]
    public void Tag_number_rule(string tag, bool valid)
    {
        var checkIn = new CheckInBagRequestValidator().Validate(new CheckInBagRequest(tag, "TK100", 10, default, null, "op", "hht", "AYT"));
        var transfer = new TransferBagRequestValidator().Validate(new TransferBagRequest(tag, "TK100", "op"));

        Assert.Equal(valid, !checkIn.Errors.Any(e => e.PropertyName == "TagNumber"));
        Assert.Equal(valid, !transfer.Errors.Any(e => e.PropertyName == "TagNumber"));
    }
}

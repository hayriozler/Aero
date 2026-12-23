using Aero.Flight.Web.Services.Flights;

namespace Aero.Flight.Tests;

public class BillingConfirmationTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, false)]
    public async Task Setting_billed_goes_ahead_only_when_confirmed(bool? answer, bool expected)
    {
        var message = "";
        var allowed = await BilledFlight.MaySetStatusAsync("SKD", "INV", "Arrival TK100", (_, text) =>
        {
            message = text;
            return Task.FromResult(answer);
        });

        Assert.Equal(expected, allowed);
        Assert.Contains("permanently read-only and cannot be changed back", message);
    }

    [Theory]
    [InlineData("SKD", "CNL")]
    [InlineData("SKD", "")]
    [InlineData("INV", "INV")]
    public async Task Other_status_changes_are_not_asked_about(string current, string next) =>
        Assert.True(await BilledFlight.MaySetStatusAsync(current, next, null, (_, _) => throw new InvalidOperationException("asked")));
}

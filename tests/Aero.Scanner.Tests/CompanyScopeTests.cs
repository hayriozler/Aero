using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Domain.Security;

namespace Aero.Scanner.Tests;

public class CompanyScopeTests
{
    private static CompanyScope Operator() => CompanyScope.From("AirportOperator", "TAV");
    private static CompanyScope Agent(string code = "CLB") => CompanyScope.From("HandlingAgent", code);

    [Theory]
    [InlineData("CLB")]
    [InlineData("HVS")]
    [InlineData(null)]
    [InlineData("")]
    public void Airport_operator_can_access_every_row(string? owner)
    {
        var scope = Operator();

        Assert.True(scope.IsAirportOperator);
        Assert.False(scope.DeniesAll);
        Assert.True(scope.CanAccess(owner));
    }

    [Fact]
    public void Handling_agent_can_access_own_company_rows()
    {
        var scope = Agent("CLB");

        Assert.True(scope.IsHandlingAgent);
        Assert.True(scope.CanAccess("CLB"));
    }

    [Theory]
    [InlineData("HVS")]
    [InlineData("CLB2")]
    [InlineData("")]
    [InlineData(null)]
    public void Handling_agent_is_denied_other_company_and_unassigned_rows(string? owner)
    {
        Assert.False(Agent("CLB").CanAccess(owner));
    }

    [Fact]
    public void Code_comparison_is_ordinal_like_the_database_filter()
    {
        // Codes are stored upper-case; a differently cased claim must not widen access.
        Assert.False(Agent("clb").CanAccess("CLB"));
        Assert.False(Agent("CLB").CanAccess("clb"));
    }

    [Fact]
    public void Claim_values_are_trimmed()
    {
        Assert.True(CompanyScope.From("  HandlingAgent ", " CLB ").CanAccess("CLB"));
    }

    [Theory]
    [InlineData("airportoperator")]
    [InlineData("AIRPORTOPERATOR")]
    public void Company_type_claim_is_case_insensitive_like_the_claims_helpers(string type)
    {
        Assert.True(CompanyScope.From(type, "TAV").IsAirportOperator);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "CLB")]
    [InlineData("", "CLB")]
    [InlineData("Supervisor", "CLB")]
    [InlineData("0", "CLB")]
    [InlineData("99", "CLB")]
    public void Caller_without_a_usable_company_type_is_denied_everything(string? type, string? code)
    {
        var scope = CompanyScope.From(type, code);

        Assert.True(scope.DeniesAll);
        Assert.False(scope.CanAccess("CLB"));
        Assert.False(scope.CanAccess(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Handling_agent_without_a_company_code_is_denied_everything(string? code)
    {
        var scope = CompanyScope.From("HandlingAgent", code);

        Assert.False(scope.IsHandlingAgent);
        Assert.True(scope.DeniesAll);
        Assert.False(scope.CanAccess(""));
        Assert.False(scope.CanAccess(null));
        Assert.False(scope.CanAccess("CLB"));
    }

    [Fact]
    public void None_is_denied_everything()
    {
        Assert.True(CompanyScope.None.DeniesAll);
        Assert.False(CompanyScope.None.CanAccess("CLB"));
        Assert.Null(CompanyScope.None.CallerType);
        Assert.Equal(CompanyType.AirportOperator, Operator().CallerType);
    }
}

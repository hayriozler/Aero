using Aero.Scanner.Domain.Enums;

namespace Aero.Scanner.Api.Extensions;

// Thin readers over CompanyScope, so the claim names and how they are parsed live in one place.
public static class HttpContextClaimsExtensions
{
    public static string GetCompanyCode(this HttpContext ctx) => ctx.GetCompanyScope().CompanyCode;

    public static bool IsAirportOperator(this HttpContext ctx) => ctx.GetCompanyScope().IsAirportOperator;

    /// <summary>True for a handling agent, whether or not its token carries a company code.</summary>
    public static bool IsHandlingAgent(this HttpContext ctx) => ctx.GetCompanyScope().CallerType == CompanyType.HandlingAgent;

    /// <summary>Returns company code and whether the user is an airport operator.</summary>
    public static (string CompanyCode, bool IsAirportOperator) GetCompanyContext(this HttpContext ctx)
    {
        var scope = ctx.GetCompanyScope();
        return (scope.CompanyCode, scope.IsAirportOperator);
    }
}

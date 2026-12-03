using Aero.Scanner.Domain.Enums;

namespace Aero.Scanner.Domain.Security;

/// <summary>
/// Who the caller is, company-wise, and which handling company's data they may reach. This is the single
/// source of the ownership rule for flights, bags and containers; the API builds it from the token claims
/// only (never from request data) and every endpoint filters through it.
///
/// <list type="bullet">
///   <item>Airport operator: sees and changes everything.</item>
///   <item>Handling agent with a company code: only rows whose owning (handling) company code equals theirs.</item>
///   <item>Anyone else (no or unknown company type, handling agent without a code): nothing. This fails closed.</item>
/// </list>
/// Owning codes are compared ordinally, exactly like the SQL filters the endpoints translate to, so the
/// in-memory rule and the database filter cannot disagree. A row with no handling company is visible to
/// the airport operator only.
/// </summary>
public readonly record struct CompanyScope
{
    private CompanyScope(CompanyType? callerType, string companyCode)
    {
        CallerType = callerType;
        CompanyCode = companyCode;
    }

    public CompanyType? CallerType { get; }

    /// <summary>The caller's own company code from the token, trimmed; empty when absent.</summary>
    public string CompanyCode { get; }

    public static CompanyScope None { get; } = new(null, string.Empty);

    /// <summary>Builds the scope from the raw <c>company_type</c> and <c>company_code</c> claim values.</summary>
    public static CompanyScope From(string? companyType, string? companyCode)
    {
        CompanyType? type = Enum.TryParse<CompanyType>(companyType?.Trim(), ignoreCase: true, out var parsed)
                            && Enum.IsDefined(parsed)
            ? parsed
            : null;
        return new CompanyScope(type, companyCode?.Trim() ?? string.Empty);
    }

    public bool IsAirportOperator => CallerType == CompanyType.AirportOperator;

    /// <summary>True for a handling agent that carries a company code, the only kind that can own-scope reads.</summary>
    public bool IsHandlingAgent => CallerType == CompanyType.HandlingAgent && CompanyCode.Length > 0;

    /// <summary>True when the caller may reach no company-owned row at all.</summary>
    public bool DeniesAll => !IsAirportOperator && !IsHandlingAgent;

    /// <summary>True when the caller may reach the row owned by <paramref name="owningCompanyCode"/>.</summary>
    public bool CanAccess(string? owningCompanyCode)
    {
        if (IsAirportOperator) return true;
        if (!IsHandlingAgent) return false;
        return owningCompanyCode is not null
            && string.Equals(owningCompanyCode, CompanyCode, StringComparison.Ordinal);
    }
}

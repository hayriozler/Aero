namespace Aero.Scanner.Contracts.Consts;

// Claim names the Scanner login adds to the access token. The same keys are returned in LoginResponse.Claims.
public static class ScannerClaimTypes
{
    public const string CompanyType = "company_type";
    public const string CompanyCode = "company_code";
    public const string CompanyName = "company_name";
    public const string DisplayName = "display_name";
}

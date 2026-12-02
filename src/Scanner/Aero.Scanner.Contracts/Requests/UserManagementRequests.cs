namespace Aero.Scanner.Contracts.Requests;

// Scanner users are Shared identity users plus a Scanner company profile.
// These types are named Scanner* on purpose so they never clash with Aero.Shared.Contracts.Requests.
public sealed record ScannerCreateUserRequest(
    string Username,
    string DisplayName,
    string Password,
    string CompanyCode,
    List<string> RoleNames);

public sealed record ScannerUpdateUserRequest(
    string DisplayName,
    List<string> RoleNames,
    string? CompanyCode = null);

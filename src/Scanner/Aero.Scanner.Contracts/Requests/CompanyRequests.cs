namespace Aero.Scanner.Contracts.Requests;

public sealed record CreateCompanyRequest(
    string Code,
    string Name,
    string Type,
    string? Email = null,
    string? Phone = null,
    string? Address = null);

public sealed record UpdateCompanyRequest(
    string Code,
    string Name,
    string Type,
    string? Email = null,
    string? Phone = null,
    string? Address = null);

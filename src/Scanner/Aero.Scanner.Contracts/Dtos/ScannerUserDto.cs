namespace Aero.Scanner.Contracts.Dtos;

public sealed record ScannerUserDto(
    int Id,
    string Username,
    string DisplayName,
    IReadOnlyList<string> Roles,
    string CompanyCode,
    string CompanyName,
    string CompanyType,
    bool IsActive,
    DateTime? LastLoginAt);

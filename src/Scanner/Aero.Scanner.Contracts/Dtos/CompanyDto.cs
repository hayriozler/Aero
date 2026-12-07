namespace Aero.Scanner.Contracts.Dtos;

public sealed record CompanyDto(
    string Code,
    string Name,
    string Type,
    DateTime CreatedAt,
    string? Email = null,
    string? Phone = null,
    string? Address = null);

using Aero.Scanner.Domain.Enums;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Companies;

public sealed class Company : AuditableEntity
{
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;

    public CompanyType Type { get; private set; }

    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? Address { get; private set; }

    // EF Core
    private Company() { }

    public static Company Create(
        string code, string name, CompanyType type,
        string? email = null, string? phone = null, string? address = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return new Company
        {
            Code = code.ToUpperInvariant().Trim(),
            Name = name.Trim(),
            Type = type,
            Email = Clean(email),
            Phone = Clean(phone),
            Address = Clean(address)
        };
    }

    public void Update(
        string code, string name, CompanyType type,
        string? email = null, string? phone = null, string? address = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        Code = code.ToUpperInvariant().Trim();
        Name = name.Trim();
        Type = type;
        Email = Clean(email);
        Phone = Clean(phone);
        Address = Clean(address);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

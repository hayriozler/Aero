using Aero.Scanner.Domain.Aggregates.Companies;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Users;

// Scanner-owned data for a Shared identity User: which company the user works for and a display name.
// UserId references Aero.Shared.Domain.Identity.User (one profile per user); it is not an inheritance relation.
public sealed class ScannerUserProfile : AuditableEntity
{
    public int UserId { get; private set; }
    public string CompanyCode { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public Company Company { get; private set; } = null!;

    // EF Core
    private ScannerUserProfile() { }

    public static ScannerUserProfile Create(int userId, string companyCode, string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(companyCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        return new ScannerUserProfile
        {
            UserId = userId,
            CompanyCode = companyCode.Trim(),
            DisplayName = displayName.Trim()
        };
    }

    public void Update(string companyCode, string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(companyCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        CompanyCode = companyCode.Trim();
        DisplayName = displayName.Trim();
    }
}

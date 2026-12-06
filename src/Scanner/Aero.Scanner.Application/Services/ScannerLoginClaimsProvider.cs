using Aero.Scanner.Application.Interfaces;
using Aero.Scanner.Contracts.Consts;
using Aero.Shared.Application.Services;
using Aero.Shared.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aero.Scanner.Application.Services;

// Adds the company claims the Scanner authorization policies need to the access token and the login response.
// A user without a Scanner profile gets no company claims, so every company-scoped policy denies it.
public sealed class ScannerLoginClaimsProvider(IScannerDbContext db) : ILoginClaimsProvider
{
    public async Task<IReadOnlyDictionary<string, string>> GetClaimsAsync(User user, CancellationToken ct)
    {
        var profile = await db.UserProfileSet
            .AsNoTracking()
            .Where(p => p.UserId == user.Id)
            .Select(p => new
            {
                p.CompanyCode,
                p.DisplayName,
                CompanyName = p.Company.Name,
                CompanyType = p.Company.Type
            })
            .FirstOrDefaultAsync(ct);

        if (profile is null)
            return new Dictionary<string, string>();

        return new Dictionary<string, string>
        {
            [ScannerClaimTypes.CompanyType] = profile.CompanyType.ToString(),
            [ScannerClaimTypes.CompanyCode] = profile.CompanyCode,
            [ScannerClaimTypes.CompanyName] = profile.CompanyName,
            [ScannerClaimTypes.DisplayName] = profile.DisplayName
        };
    }
}

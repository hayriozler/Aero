using Aero.Shared.Application.Services;
﻿using Aero.Shared.Domain;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Aero.Shared.Infrastructure.Services;

public sealed class JwtTokenService : IJwtTokenService
{
    public (string Token, DateTime ExpiresAt) GenerateToken(JwtOptions jwtOptions)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiresAt = DateTime.UtcNow.AddMinutes(jwtOptions.ExpiryMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub,        jwtOptions.User.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, jwtOptions.User.Username),
            new(JwtRegisteredClaimNames.Jti,        Guid.NewGuid().ToString())
        };

        if (jwtOptions.TenantId.Length > 0)
            claims.Add(new Claim("tenant", jwtOptions.TenantId));

        if (jwtOptions.ExtraClaims is not null)
        {
            foreach (var (type, value) in jwtOptions.ExtraClaims)
                claims.Add(new Claim(type, value));
        }

        foreach (var role in jwtOptions.User.Roles)
        {
            claims.Add(new Claim("role", role.RoleName));
        }
        var token = new JwtSecurityToken(
            issuer: jwtOptions.Issuer,
            audience: jwtOptions.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresAt,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    public string GenerateRefreshToken()
    {
        var bytes = new byte[64];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes);
    }

    public string HashRefreshToken(string token) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

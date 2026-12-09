namespace Aero.Scanner.Contracts.Dtos;

public sealed record DeviceTokenResponse(string Token, DateTime ExpiresAt, string DeviceName, string CompanyCode);

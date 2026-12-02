namespace Aero.Flight.Contracts.Responses.Metadatas;

public sealed record CompanyResponse(
    string Code, string? Name, string? DisplayName, string? CompanyTypeCode,
    string? TaxNumber, string? BillingAddress, string? BankAccount, string? InvoiceCurrency);

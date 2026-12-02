namespace Aero.Flight.Contracts.Requests.Metadatas;

public sealed record CompanyRequest(
    string Code, string? Name, string? DisplayName, string? CompanyTypeCode,
    string? TaxNumber, string? BillingAddress, string? BankAccount, string? InvoiceCurrency);

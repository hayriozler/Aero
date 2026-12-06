using Aero.Flight.Application.Metadatas.Validators;
using Aero.Flight.Contracts.Requests.Metadatas;
using Aero.Shared.Application.Tenancy;
using Aero.Shared.Contracts.Responses;

namespace Aero.Flight.Tests;

public class AirportTimezoneValidatorTests
{
    private readonly AirportMetadataRequestValidator _validator = new(new FakeCatalog());

    [Theory]
    [InlineData("Europe/Amsterdam")]
    [InlineData("europe/amsterdam")]
    [InlineData(null)]
    public async Task A_time_zone_from_the_tenant_catalog_or_none_is_accepted(string? timezone) =>
        Assert.True((await _validator.ValidateAsync(Airport(timezone), TestContext.Current.CancellationToken)).IsValid);

    [Fact]
    public async Task A_time_zone_not_in_the_tenant_catalog_is_rejected()
    {
        var result = await _validator.ValidateAsync(Airport("Mars/Olympus"), TestContext.Current.CancellationToken);

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(AirportRequest.TimezoneCode));
    }

    private static AirportRequest Airport(string? timezone) => new("AMS", "AMS", "EHAM", "Schiphol", "Amsterdam", "NL", timezone);

    private sealed class FakeCatalog : ITimezoneCatalog
    {
        public Task<IReadOnlyList<TimezoneResponse>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TimezoneResponse>>([new("Europe/Amsterdam", "(UTC+01:00) Europe/Amsterdam")]);

        public Task<bool> ExistsAsync(string code, CancellationToken ct = default) =>
            Task.FromResult(string.Equals(code, "Europe/Amsterdam", StringComparison.OrdinalIgnoreCase));
    }
}

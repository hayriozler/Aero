using Aero.Scanner.Contracts.Dtos;

namespace Aero.Scanner.WebApp.Services;

public sealed class DepartureBagApiClient(HttpClient client)
{
    private const string _loadFailed = "The bag list could not be loaded. Please try again.";

    /// <summary>The bags of a departure flight (the BRS flight id). An error is told apart from a flight without bags.</summary>
    public async Task<(IReadOnlyList<DepartureBagDto> Bags, string? Error)> GetBagsForFlightAsync(int flightId, CancellationToken ct = default)
    {
        try
        {
            var response = await client.GetAsync($"/api/departure/bags?flightId={flightId}", ct);
            if (!response.IsSuccessStatusCode)
                return ([], _loadFailed);
            return (await response.Content.ReadFromJsonAsync<List<DepartureBagDto>>(ct) ?? [], null);
        }
        catch
        {
            return ([], _loadFailed);
        }
    }
}

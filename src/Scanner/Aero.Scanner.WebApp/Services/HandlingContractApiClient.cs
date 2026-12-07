using Aero.Scanner.Contracts.Dtos;
using Aero.Scanner.Contracts.Requests;

namespace Aero.Scanner.WebApp.Services;

public sealed class HandlingContractApiClient(HttpClient client, ILogger<HandlingContractApiClient> logger)
{
    // Why the last list load failed, so the page can say so instead of showing an empty list.
    public string? LastError { get; private set; }

    public async Task<IReadOnlyList<AirlineHandlingContractDto>> GetAllAsync(CancellationToken ct = default)
    {
        LastError = null;
        try
        {
            var response = await client.GetAsync("/api/handling-contracts", ct);
            if (!response.IsSuccessStatusCode)
            {
                LastError = $"The contracts could not be loaded ({(int)response.StatusCode} {response.ReasonPhrase}). {await response.ReadApiErrorAsync(ct)}".Trim();
                logger.LogWarning("GET /api/handling-contracts returned {Status}", (int)response.StatusCode);
                return [];
            }
            return await response.Content.ReadFromJsonAsync<List<AirlineHandlingContractDto>>(ct) ?? [];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastError = "The contracts could not be loaded: " + ex.Message;
            logger.LogError(ex, "Loading the handling contracts failed");
            return [];
        }
    }

    public async Task<AirlineHandlingContractDto?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        try
        {
            return await client.GetFromJsonAsync<AirlineHandlingContractDto>(
                $"/api/handling-contracts/{id}", ct);
        }
        catch { return null; }
    }

    public async Task<(bool Success, AirlineHandlingContractDto? Result, string? Error)> CreateAsync(
        CreateAirlineHandlingContractRequest request, CancellationToken ct = default)
    {
        try
        {
            var response = await client.PostAsJsonAsync("/api/handling-contracts", request, ct);
            if (response.IsSuccessStatusCode)
            {
                var dto = await response.Content.ReadFromJsonAsync<AirlineHandlingContractDto>(ct);
                return (true, dto, null);
            }
            var error = await response.ReadApiErrorAsync(ct);
            return (false, null, error);
        }
        catch (Exception ex) { return (false, null, ex.Message); }
    }

    public async Task<(bool Success, AirlineHandlingContractDto? Result, string? Error)> UpdateAsync(
        int id, UpdateAirlineHandlingContractRequest request, CancellationToken ct = default)
    {
        try
        {
            var response = await client.PutAsJsonAsync($"/api/handling-contracts/{id}", request, ct);
            if (response.IsSuccessStatusCode)
            {
                var dto = await response.Content.ReadFromJsonAsync<AirlineHandlingContractDto>(ct);
                return (true, dto, null);
            }
            var error = await response.ReadApiErrorAsync(ct);
            return (false, null, error);
        }
        catch (Exception ex) { return (false, null, ex.Message); }
    }

    public async Task<bool> DeactivateAsync(int id, CancellationToken ct = default)
    {
        try
        {
            var response = await client.PostAsync($"/api/handling-contracts/{id}/deactivate", null, ct);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task<(bool Success, string? Error)> DeleteAsync(int id, CancellationToken ct = default)
    {
        try
        {
            var response = await client.DeleteAsync($"/api/handling-contracts/{id}", ct);
            return response.IsSuccessStatusCode ? (true, null) : (false, await response.ReadApiErrorAsync(ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return (false, ex.Message); }
    }

    public async Task<IReadOnlyList<CompanyDto>> GetHandlingAgentCompaniesAsync(CancellationToken ct = default)
    {
        try
        {
            var all = await client.GetFromJsonAsync<List<CompanyDto>>("/api/companies", ct) ?? [];
            return [.. all.Where(c => c.Type == "HandlingAgent")];
        }
        catch { return []; }
    }
}

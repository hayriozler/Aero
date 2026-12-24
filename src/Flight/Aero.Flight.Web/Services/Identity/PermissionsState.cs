namespace Aero.Flight.Web.Services.Identity;

public sealed class PermissionsState(IPermissionsClient client)
{
    private Task<IReadOnlySet<string>>? _loaded;

    public Task<IReadOnlySet<string>> GetAsync() => _loaded ??= LoadAsync();

    public async Task<bool> CanAsync(string code) => (await GetAsync()).Contains(code);

    private async Task<IReadOnlySet<string>> LoadAsync()
    {
        try
        {
            return await client.GetMineAsync();
        }
        catch (Exception)
        {
            _loaded = null;
            return new HashSet<string>();
        }
    }
}

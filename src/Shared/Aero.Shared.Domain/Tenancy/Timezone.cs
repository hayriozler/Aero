namespace Aero.Shared.Domain.Tenancy;

// One of the time zones a tenant or an airport can be in, in the tenant catalog. Code is the IANA id
// (e.g. "Europe/Istanbul"), which TimeZoneInfo.FindSystemTimeZoneById accepts on every platform.
public sealed class Timezone
{
    public string Code { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;

    private Timezone() { }

    public static Timezone Create(string code, string description) => new() { Code = code, Description = description };

    public void Update(string description) => Description = description;
}

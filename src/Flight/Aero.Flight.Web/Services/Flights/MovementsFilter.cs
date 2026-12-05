namespace Aero.Flight.Web.Services.Flights;

// The Movements filters (without the dates); the Gantt applies the same ones.
public sealed record MovementsFilter(
    IReadOnlyList<string>? Directions = null,
    string? AirlineCode = null,
    string? Search = null,
    IReadOnlyList<string>? TerminalCodes = null,
    IReadOnlyList<string>? CountryTypes = null,
    IReadOnlyList<string>? Statuses = null)
{
    public static readonly MovementsFilter None = new();

    public bool IsEmpty =>
        Directions is not { Count: > 0 } && string.IsNullOrWhiteSpace(AirlineCode) && string.IsNullOrWhiteSpace(Search)
        && TerminalCodes is not { Count: > 0 } && CountryTypes is not { Count: > 0 } && Statuses is not { Count: > 0 };

    // The query string the flights and resources endpoints read.
    public void AppendTo(List<string> query)
    {
        AddAll(query, "direction", Directions);
        if (!string.IsNullOrWhiteSpace(Search))
            query.Add($"search={Uri.EscapeDataString(Search)}");
        AddAll(query, "terminalCode", TerminalCodes);
        AddAll(query, "countryType", CountryTypes);
        if (!string.IsNullOrWhiteSpace(AirlineCode))
            query.Add($"airlineCode={Uri.EscapeDataString(AirlineCode)}");
        AddAll(query, "statuses", Statuses);
    }

    // Equal for equal filters; record equality compares the lists by reference.
    public string Key
    {
        get
        {
            var query = new List<string>();
            AppendTo(query);
            return string.Join('&', query);
        }
    }

    // A short line for the Gantt, saying which filters hide flights.
    public string Describe()
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Search)) parts.Add($"flight {Search}");
        if (!string.IsNullOrWhiteSpace(AirlineCode)) parts.Add($"airline {AirlineCode}");
        if (Directions is { Count: > 0 }) parts.Add(string.Join("/", Directions));
        if (TerminalCodes is { Count: > 0 }) parts.Add($"terminal {string.Join(", ", TerminalCodes)}");
        if (CountryTypes is { Count: > 0 }) parts.Add($"country type {string.Join(", ", CountryTypes)}");
        if (Statuses is { Count: > 0 }) parts.Add($"status {string.Join(", ", Statuses)}");
        return string.Join(" · ", parts);
    }

    private static void AddAll(List<string> query, string name, IReadOnlyList<string>? values)
    {
        foreach (var value in values ?? [])
            query.Add($"{name}={Uri.EscapeDataString(value)}");
    }
}

// The Movements filters of this browser session, shared by the Movements and Gantt tabs.
public sealed class MovementsFilterState
{
    public MovementsFilter Current { get; private set; } = MovementsFilter.None;

    public event Func<Task>? Changed;

    public async Task SetAsync(MovementsFilter filter)
    {
        if (filter.Key == Current.Key)
            return;

        Current = filter;
        if (Changed is { } changed)
            await changed();
    }
}

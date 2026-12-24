namespace Aero.Flight.Web.Services.Identity;

public sealed record PermissionGridRow(string Area, IReadOnlyDictionary<string, PermissionDto> Cells);

public sealed record PermissionGrid(IReadOnlyList<string> Actions, IReadOnlyList<PermissionGridRow> Rows)
{
    private static readonly string[] _actionOrder = ["view", "create", "update", "delete"];

    private static readonly Dictionary<string, string> _areaTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["flight"] = "Flights",
        ["seasonalflightschedule"] = "Seasonal schedule",
        ["metadata"] = "Metadata (lookups)",
        ["rule"] = "Rules",
        ["role"] = "Roles",
        ["user"] = "Users",
        ["settings"] = "Settings",
    };

    public static PermissionGrid Build(IEnumerable<PermissionDto> permissions)
    {
        var rows = new List<PermissionGridRow>();
        var actions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var area in permissions.GroupBy(p => Split(p.Code).Area, StringComparer.OrdinalIgnoreCase).OrderBy(g => Title(g.Key), StringComparer.OrdinalIgnoreCase))
        {
            var cells = new Dictionary<string, PermissionDto>(StringComparer.OrdinalIgnoreCase);
            foreach (var permission in area)
            {
                var action = Split(permission.Code).Action;
                cells[action] = permission;
                actions.Add(action);
            }

            rows.Add(new PermissionGridRow(Title(area.Key), cells));
        }

        var ordered = actions.OrderBy(a => Rank(a)).ThenBy(a => a, StringComparer.OrdinalIgnoreCase).ToList();
        return new PermissionGrid(ordered, rows);
    }

    public static string ActionTitle(string action) => char.ToUpperInvariant(action[0]) + action[1..].ToLowerInvariant();

    private static (string Area, string Action) Split(string code)
    {
        var dot = code.LastIndexOf('.');
        return dot < 0 ? (code, "other") : (code[..dot], code[(dot + 1)..]);
    }

    private static string Title(string area) => _areaTitles.TryGetValue(area, out var title) ? title : ActionTitle(area);

    private static int Rank(string action)
    {
        var index = Array.FindIndex(_actionOrder, a => string.Equals(a, action, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? _actionOrder.Length : index;
    }
}

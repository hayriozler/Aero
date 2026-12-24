namespace Aero.Shared.Domain.Identity;

public static class Permissions
{
    public const string UserView = "user.view";
    public const string UserCreate = "user.create";
    public const string UserUpdate = "user.update";
    public const string UserDelete = "user.delete";
    public const string RoleView = "role.view";
    public const string RoleCreate = "role.create";
    public const string RoleUpdate = "role.update";
    public const string RoleDelete = "role.delete";

    public static readonly IReadOnlyList<(string Code, string Description)> All =
   [
        (UserView, "View users"),
        (UserCreate, "Create users"),
        (UserUpdate, "Update users and assign their roles"),
        (UserDelete, "Delete users"),
        (RoleView, "View roles and permissions"),
        (RoleCreate, "Create roles"),
        (RoleUpdate, "Update roles and their permissions"),
        (RoleDelete, "Delete roles")
    ];

    public static readonly IReadOnlyDictionary<string, string[]> Replaced = new Dictionary<string, string[]>
    {
        ["user.manage"] = [UserView, UserCreate, UserUpdate, UserDelete],
        ["role.manage"] = [RoleView, RoleCreate, RoleUpdate, RoleDelete],
    };
}

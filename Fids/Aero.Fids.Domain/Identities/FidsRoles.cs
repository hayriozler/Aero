namespace Aero.Fids.Domain.Identities;

public static class FidsRoles
{
    public const string Admin = "Admin";

    // Every role a FIDS user can be given; the user dialogs list these.
    public static readonly IReadOnlyList<string> All = [Admin];
}


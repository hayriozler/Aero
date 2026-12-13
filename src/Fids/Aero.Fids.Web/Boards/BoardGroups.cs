namespace Aero.Fids.Web.Boards;

internal static class BoardGroups
{
    // Every screen of the tenant, whatever it shows.
    public static string NameForTenant(string tenantId) =>
        $"{tenantId.ToLowerInvariant()}:screens";

    // The screens of the tenant that show the airport's language, so a change of it reaches them and not the others.
    public static string NameForFollowingLanguage(string tenantId) =>
        $"{tenantId.ToLowerInvariant()}:screens:language";

    public static string NameForList(string tenantId, string type) =>
        $"{tenantId.ToLowerInvariant()}:board:{type.ToLowerInvariant()}";

    public static string NameForResource(string tenantId, string type, string code) =>
        $"{tenantId.ToLowerInvariant()}:resource:{type.ToLowerInvariant()}:{code.ToLowerInvariant()}";

    public static string NameForResourceOverview(string tenantId, string type) =>
        $"{tenantId.ToLowerInvariant()}:resource-overview:{type.ToLowerInvariant()}";
}

namespace Aero.Flight.Web.Services.Metadatas;

// Shared MudAutocomplete SearchFunc backing for "pick a Metadata row by code" fields (payer
// company, handling agent, handling service, ...) — matches search text against every string
// field on the row (not just code/name), same behavior FlightServiceEditDialog established first.
internal static class MetadataCodeSearch
{
    public static async Task<IEnumerable<string>> SearchAsync(
        IMetadataClient Metadata, string route, string search, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
            return [];

        try
        {
            return CodeSearch.Find(await Metadata.GetAllAsync(route, ct), search);
        }
        catch (Exception)
        {
            return [];
        }
    }

    // Same as SearchAsync, but also fills in a "Code — label" string per returned code (for a
    // MudAutocomplete ItemTemplate) so the dropdown can show more than the bare code. Populates
    // `labels` as a side effect rather than returning pairs, matching how ItemTemplate/ToStringFunc
    // need a code-keyed lookup rather than a list.
    public static async Task<IEnumerable<string>> SearchWithLabelsAsync(
        IMetadataClient Metadata, string route, string search, Dictionary<string, string> labels, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
            return [];

        try
        {
            return CodeSearch.Find(await Metadata.GetAllAsync(route, ct), search, labels);
        }
        catch (Exception)
        {
            return [];
        }
    }
}

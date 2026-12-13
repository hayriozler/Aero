namespace Aero.Shared.Domain;

/// <summary>A row that records who created it and who last changed it. <c>DataStoreContext</c> stamps it on save.</summary>
public interface IAuditable
{
    void StampCreated(string user, DateTimeOffset now);
    void StampModified(string user, DateTimeOffset now);
}

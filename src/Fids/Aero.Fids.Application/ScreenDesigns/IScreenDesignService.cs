using Aero.Fids.Contracts.Responses;

namespace Aero.Fids.Application.ScreenDesigns;

// The signed-in tenant's screen designs, for the admin pages.
public interface IScreenDesignService
{
    Task<IReadOnlyList<ScreenDesignResponse>> ListAsync(CancellationToken ct);
    Task<IReadOnlyList<ScreenDesignVersionResponse>> ListVersionsAsync(long designId, CancellationToken ct);

    // Starts a design as a copy of a base design, as version 1. It is not published yet.
    Task<ScreenDesignResponse> CreateFromBaseAsync(string name, string screenType, string? description, string baseKey, CancellationToken ct);
    // Starts a design from an uploaded zip, as version 1. It is not published yet.
    Task<ScreenDesignResponse> CreateFromZipAsync(string name, string screenType, string? description, Stream zip, CancellationToken ct);
    Task<ScreenDesignResponse> UpdateAsync(long designId, string name, string? description, CancellationToken ct);
    Task DeleteAsync(long designId, CancellationToken ct);

    // Adds the next version from an uploaded zip. It is not published yet.
    Task<ScreenDesignVersionResponse> UploadVersionAsync(long designId, Stream zip, string? note, CancellationToken ct);
    // Makes the version the one screens show; an older version can be published again to roll back.
    Task PublishAsync(long designId, long versionId, CancellationToken ct);
    Task DeleteVersionAsync(long designId, long versionId, CancellationToken ct);
    // Makes the design the one every display client of its type shows unless it names its own.
    Task SetDefaultAsync(long designId, bool isDefault, CancellationToken ct);

    Task<IReadOnlyList<PackageFile>> GetVersionFilesAsync(long designId, long versionId, CancellationToken ct);

    Task<IReadOnlyList<ScreenDesignFileResponse>> ListFilesAsync(long designId, long versionId, CancellationToken ct);
    Task<string> ReadTextFileAsync(long designId, long versionId, string path, CancellationToken ct);
    // Saves a version's files with the changes as the next version: path to new text, or to null to delete the file.
    Task<ScreenDesignVersionResponse> SaveVersionAsync(
        long designId, long fromVersionId, IReadOnlyDictionary<string, string?> changes, string? note, CancellationToken ct);
}

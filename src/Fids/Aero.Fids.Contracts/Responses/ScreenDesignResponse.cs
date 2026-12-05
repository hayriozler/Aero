namespace Aero.Fids.Contracts.Responses;

public sealed record ScreenDesignResponse(
    long Id,
    string Name,
    string ScreenType,
    string? Description,
    bool IsDefault,
    long? PublishedVersionId,
    int? PublishedVersionNumber,
    int VersionCount,
    int DisplayClientCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record ScreenDesignVersionResponse(
    long Id,
    int Number,
    string EntryFile,
    string? Note,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    bool IsPublished,
    int FileCount,
    long TotalBytes);

public sealed record ScreenDesignFileResponse(string Path, string ContentType, int Size, bool IsText);

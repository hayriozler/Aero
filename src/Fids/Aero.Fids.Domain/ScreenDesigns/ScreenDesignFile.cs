namespace Aero.Fids.Domain.ScreenDesigns;

public sealed class ScreenDesignFile
{
    public long Id { get; private set; }
    public long ScreenDesignVersionId { get; private set; }
    // Relative to the version's root, with forward slashes, e.g. css/board.css.
    public string Path { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public byte[] Content { get; private set; } = [];
    public int Size { get; private set; }
    // SHA-256 of the content, hex: the ETag screens revalidate with.
    public string Hash { get; private set; } = string.Empty;

    private ScreenDesignFile() { }

    public static ScreenDesignFile Create(string path, string contentType, byte[] content, string hash) => new()
    {
        Path = path,
        ContentType = contentType,
        Content = content,
        Size = content.Length,
        Hash = hash,
    };
}

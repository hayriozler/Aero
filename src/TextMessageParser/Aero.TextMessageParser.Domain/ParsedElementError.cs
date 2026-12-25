namespace Aero.TextMessageParser.Domain;

public sealed class ParsedElementError
{
    public long Id { get; private set; }
    public long MessageId { get; private set; }
    public string ErrorCode { get; private set; } = null!;
    public string? ErrorDescription { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }
    private ParsedElementError() { }
    public static ParsedElementError Create(long messageId, string errorCode, string? errorDescription) =>
    new()
    {
        MessageId = messageId,
        ErrorCode = errorCode,
        ErrorDescription = errorDescription,
        CreatedAtUtc = DateTime.UtcNow
    };
}

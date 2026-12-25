namespace Aero.TextMessageParser.Domain;

/// <summary>A text refused at the API (400, 413). It never became a <see cref="TextMessage"/>.</summary>
public sealed class RejectedMessage
{
    public const int MaxRawLength = 10_000;

    public long Id { get; private set; }
    public string? RawMessage { get; private set; }
    public string Title { get; private set; } = null!;
    public string Detail { get; private set; } = null!;
    public string? ClientIp { get; private set; }
    public string? ClientId { get; private set; }
    public string? TenantId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private RejectedMessage() { }

    public static RejectedMessage Create(string? rawMessage, string title, string detail, string? clientIp, string? clientId, string? tenantId) =>
        new()
        {
            RawMessage = rawMessage is { Length: > MaxRawLength } ? rawMessage[..MaxRawLength] : rawMessage,
            Title = title,
            Detail = detail,
            ClientIp = clientIp,
            ClientId = clientId,
            TenantId = tenantId,
            CreatedAtUtc = DateTime.UtcNow
        };
}

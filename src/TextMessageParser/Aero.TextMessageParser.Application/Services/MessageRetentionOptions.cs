namespace Aero.TextMessageParser.Application.Services;

public sealed class MessageRetentionOptions
{
    public const string Section = "MessageRetention";

    /// <summary>How many days after its first receipt a text message is kept, with its errors and events.</summary>
    public int Days { get; set; } = 90;
}

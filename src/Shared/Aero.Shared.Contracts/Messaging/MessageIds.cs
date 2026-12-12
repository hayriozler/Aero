using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Aero.Shared.Contracts.Messaging;

/// <summary>The event streams of the parser. Each numbers its events on its own.</summary>
public static class MessageStreams
{
    public const string Departure = "departure";
    public const string Arrival = "arrival";
    public const string Flight = "flight";
}

public static class MessageIds
{
    /// <summary>
    /// The id of one event of a tenant's stream. It depends on nothing but the arguments, so every process, the pull feed,
    /// a broker publisher and a replay give the same event the same id. Changing this calculation breaks deduplication
    /// against everything already received.
    /// </summary>
    public static Guid For(string tenantId, string stream, long eventId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(stream);

        var name = string.Create(CultureInfo.InvariantCulture,
            $"{tenantId.ToUpperInvariant()}\n{stream.ToLowerInvariant()}\n{eventId}");
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(name), hash);

        // A version 8 UUID (RFC 9562): the first 16 bytes of the hash with the version and variant bits set.
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }
}

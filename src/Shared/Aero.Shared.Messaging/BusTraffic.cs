using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Aero.Shared.Messaging;

/// <summary>
/// One Debug line for each message sent to or received from the broker. Nothing is built when Debug is off, and a failure
/// while formatting is logged as a short line and never reaches the caller.
/// </summary>
public static class BusTraffic
{
    public const int MaxLoggedChars = 8 * 1024;
    public const int MaxDecompressedBytes = 64 * 1024;
    private const int _maxHeaders = 20;
    private const int _maxHeaderValueChars = 100;

    private static readonly string[] _sensitive = ["authorization", "token", "password", "secret", "apikey", "api-key", "api_key", "cookie", "credential"];
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static void Sent(ILogger logger, string exchange, string routingKey, string? type, string? messageId,
        string? contentEncoding, ReadOnlyMemory<byte> body, IEnumerable<KeyValuePair<string, object?>>? headers) =>
        Log(logger, "Sent", exchange, routingKey, type, messageId, contentEncoding, body, headers);

    public static void Received(ILogger logger, string exchange, string routingKey, string? type, string? messageId,
        string? contentEncoding, ReadOnlyMemory<byte> body, IEnumerable<KeyValuePair<string, object?>>? headers) =>
        Log(logger, "Received", exchange, routingKey, type, messageId, contentEncoding, body, headers);

    private static void Log(ILogger logger, string direction, string exchange, string routingKey, string? type, string? messageId,
        string? contentEncoding, ReadOnlyMemory<byte> body, IEnumerable<KeyValuePair<string, object?>>? headers)
    {
        if (!logger.IsEnabled(LogLevel.Debug))
            return;

        try
        {
            logger.LogDebug("[bus] {Line}", Format(direction, exchange, routingKey, type, messageId, contentEncoding, body, headers));
        }
        catch (Exception ex)
        {
            try
            {
                logger.LogDebug("[bus] {Direction} on {Exchange}/{RoutingKey}: could not format the message ({Error}).", direction, exchange, routingKey, ex.GetType().Name);
            }
            catch
            {
                // Logging must never change what the bus does.
            }
        }
    }

    public static string Format(string direction, string exchange, string routingKey, string? type, string? messageId,
        string? contentEncoding, ReadOnlyMemory<byte> body, IEnumerable<KeyValuePair<string, object?>>? headers) =>
        $"{direction} exchange={exchange} routingKey={routingKey} type={type ?? "-"} messageId={messageId ?? "-"} " +
        $"encoding={(string.IsNullOrEmpty(contentEncoding) ? "-" : contentEncoding)} bytes={body.Length} " +
        $"headers={{{FormatHeaders(headers)}}} body={FormatBody(contentEncoding, body)}";

    private static string FormatHeaders(IEnumerable<KeyValuePair<string, object?>>? headers)
    {
        if (headers is null)
            return string.Empty;

        var text = new StringBuilder();
        var count = 0;
        foreach (var (name, raw) in headers)
        {
            if (IsSensitive(name))
                continue;
            if (count++ == _maxHeaders)
            {
                text.Append(", ...");
                break;
            }

            var value = raw switch { byte[] bytes => Encoding.UTF8.GetString(bytes), null => "", _ => Convert.ToString(raw, System.Globalization.CultureInfo.InvariantCulture) ?? "" };
            if (value.Length > _maxHeaderValueChars)
                value = value[.._maxHeaderValueChars] + "...";
            if (text.Length > 0)
                text.Append(", ");
            text.Append(name).Append('=').Append(value);
        }

        return text.ToString();
    }

    private static bool IsSensitive(string name) =>
        _sensitive.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static string FormatBody(string? contentEncoding, ReadOnlyMemory<byte> body)
    {
        if (body.IsEmpty)
            return "(empty)";

        byte[] bytes;
        bool cut;
        if (string.IsNullOrEmpty(contentEncoding))
        {
            cut = body.Length > MaxDecompressedBytes;
            bytes = cut ? body[..MaxDecompressedBytes].ToArray() : body.ToArray();
        }
        else if (contentEncoding.Equals("gzip", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                (bytes, cut) = Inflate(body);
            }
            catch (InvalidDataException)
            {
                return $"(not valid gzip, {body.Length} bytes)";
            }
        }
        else
        {
            return $"(content-encoding {contentEncoding}, {body.Length} bytes not shown)";
        }

        if (cut)
            bytes = WithoutPartialCharacter(bytes);

        string text;
        try
        {
            text = _strictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return $"(binary, {body.Length} bytes not shown)";
        }

        var total = cut ? $"at least {bytes.Length} bytes" : $"{bytes.Length} bytes";
        if (text.Length <= MaxLoggedChars)
            return cut ? $"{text} [truncated, the full size is {total}]" : text;

        var length = char.IsHighSurrogate(text[MaxLoggedChars - 1]) ? MaxLoggedChars - 1 : MaxLoggedChars;
        return $"{text[..length]} [truncated, showing the first {length} of {text.Length}{(cut ? "+" : "")} characters, {total}]";
    }

    private static (byte[] Bytes, bool Cut) Inflate(ReadOnlyMemory<byte> body)
    {
        using var input = new MemoryStream(body.ToArray(), writable: false);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        var buffer = new byte[MaxDecompressedBytes + 1];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = gzip.Read(buffer, read, buffer.Length - read);
            if (n == 0)
                break;
            read += n;
        }

        return read > MaxDecompressedBytes ? (buffer[..MaxDecompressedBytes], true) : (buffer[..read], false);
    }

    // A cut in the middle of a multi-byte character must not make valid text look like binary.
    private static byte[] WithoutPartialCharacter(byte[] bytes)
    {
        var end = bytes.Length;
        var back = 0;
        while (end > 0 && back < 4 && (bytes[end - 1] & 0xC0) == 0x80)
        {
            end--;
            back++;
        }

        if (end > 0 && bytes[end - 1] >= 0xC0)
            end--;
        else
            end = bytes.Length;

        return bytes[..end];
    }
}

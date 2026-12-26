using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Aero.Shared.Messaging.Tests;

public class BusTrafficTests
{
    private static string Format(byte[] body, string? encoding = null, Dictionary<string, object?>? headers = null) =>
        BusTraffic.Format("Sent", "ex", "t1.flight.updated", "FlightUpdated", "id-1", encoding, body, headers);

    private static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(data);
        return output.ToArray();
    }

    [Fact]
    public void Plain_body_and_properties_are_shown()
    {
        var line = Format("""{"a":1}"""u8.ToArray(), headers: new() { ["tenant"] = "t1" });

        Assert.Contains("Sent exchange=ex routingKey=t1.flight.updated type=FlightUpdated messageId=id-1", line);
        Assert.Contains("bytes=7", line);
        Assert.Contains("headers={tenant=t1}", line);
        Assert.EndsWith("""body={"a":1}""", line);
    }

    [Fact]
    public void Sensitive_headers_are_skipped()
    {
        var line = Format("x"u8.ToArray(), headers: new() { ["Authorization"] = "Bearer abc", ["x-api-token"] = "t", ["tenant"] = "t1" });

        Assert.DoesNotContain("Bearer", line);
        Assert.DoesNotContain("x-api-token", line);
        Assert.Contains("tenant=t1", line);
    }

    [Fact]
    public void Gzip_body_is_decompressed()
    {
        var line = Format(Gzip("""{"hello":"world"}"""u8.ToArray()), "gzip");

        Assert.EndsWith("""body={"hello":"world"}""", line);
    }

    [Fact]
    public void Long_body_is_cut_with_its_size()
    {
        var line = Format(Encoding.UTF8.GetBytes(new string('a', 20_000)));

        Assert.Contains("truncated, showing the first 8192 of 20000 characters", line);
        Assert.DoesNotContain(new string('a', 8193), line);
    }

    [Fact]
    public void Huge_gzip_body_is_read_only_up_to_the_limit()
    {
        var line = Format(Gzip(Encoding.UTF8.GetBytes(new string('b', 1_000_000))), "gzip");

        Assert.Contains("truncated", line);
        Assert.Contains("at least 65536 bytes", line);
    }

    [Fact]
    public void Invalid_bytes_show_only_the_size()
    {
        var line = Format([0xFF, 0xFE, 0x00, 0x80, 0x81]);

        Assert.EndsWith("body=(binary, 5 bytes not shown)", line);
    }

    [Fact]
    public void Corrupt_gzip_shows_only_the_size()
    {
        var line = Format([1, 2, 3, 4], "gzip");

        Assert.Contains("not valid gzip, 4 bytes", line);
    }

    [Fact]
    public void Nothing_is_built_when_debug_is_off()
    {
        var logger = new CapturingLogger(LogLevel.Information);

        BusTraffic.Sent(logger, "ex", "rk", null, null, null, "x"u8.ToArray(), new ThrowingHeaders());

        Assert.Empty(logger.Lines);
    }

    [Fact]
    public void A_formatting_failure_is_logged_short_and_does_not_throw()
    {
        var logger = new CapturingLogger(LogLevel.Debug);

        BusTraffic.Sent(logger, "ex", "rk", null, null, null, "x"u8.ToArray(), new ThrowingHeaders());

        var line = Assert.Single(logger.Lines);
        Assert.Contains("could not format", line);
    }

    [Fact]
    public void Debug_line_is_written_when_enabled()
    {
        var logger = new CapturingLogger(LogLevel.Debug);

        BusTraffic.Received(logger, "ex", "rk", "T", "m", null, "hi"u8.ToArray(), null);

        Assert.StartsWith("[bus] Received exchange=ex routingKey=rk", Assert.Single(logger.Lines));
    }

    private sealed class ThrowingHeaders : IEnumerable<KeyValuePair<string, object?>>
    {
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => throw new InvalidOperationException("headers were read");

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class CapturingLogger(LogLevel minimum) : ILogger
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= minimum;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }
}

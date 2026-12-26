using System.IO.Compression;

namespace Aero.Flight.Contracts.Datasets;

public static class DatasetGzip
{
    public const string ContentEncoding = "gzip";

    public static byte[] Compress(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(data);
        return output.ToArray();
    }

    // Reads at most maxBytes of inflated data; a bigger payload throws, so a small message cannot fill the memory.
    public static byte[] Decompress(ReadOnlySpan<byte> data, int maxBytes = DatasetLimits.MaxUncompressedBytes)
    {
        using var input = new MemoryStream(data.ToArray());
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (output.Length + read > maxBytes)
                throw new InvalidDataException($"The inflated message is bigger than {maxBytes} bytes.");
            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }
}

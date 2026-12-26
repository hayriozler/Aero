using System.IO.Compression;
using System.Text.Json;

namespace Aero.Scanner.DataExchange.AeroFlightSource;

// Private mirror of Aero.Flight.Contracts (Topology and Datasets): the Scanner does not reference Flight projects.
// The names and JSON shapes must stay as docs/flight-dataset-messaging.md defines them.
internal static class FlightDataset
{
    public const string RequestExchange = "aeroflight.dataset-requests";
    public const string ReplyExchange = "aeroflight.dataset-replies";
    public const string ReplyQueue = "aeroscanner.dataset-replies";
    // The dead-letter queue of the reply queue, named as RabbitMqConsumer.DeadLetterQueueOf names it (FIDS gets aerofids.dataset-replies.dead
    // from its consumer). A plain queue without arguments, so declaring it never conflicts with the reply queue a broker already has.
    public const string ReplyDeadQueue = ReplyQueue + ".dead";
    public const string RequestRoutingKey = "dataset.requested";
    public const string ReplyBinding = "scanner.*";
    public const string Service = "scanner";
    public const string Flights = "flights";

    public const string TenantHeader = "tenant";
    public const string RequestIdHeader = "x-request-id";
    public const string ReplyServiceHeader = "x-reply-service";

    public const string ReplyType = "dataset.reply";
    public const string ErrorType = "dataset.error";
    public const string GzipEncoding = "gzip";
    public const string Completed = "completed";

    public const int SchemaVersion = 1;
    public const int MaxRangeDays = 3;
    public const int MaxUncompressedBytes = 8 * 1024 * 1024;
    public const string DefaultFlightTypeCode = "J";
    public static readonly TimeSpan RequestTtl = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(30);

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string ReplyKey(string requestId) => $"{Service}.{requestId}";

    // Reads at most maxBytes of inflated data; a bigger payload throws.
    public static byte[] Decompress(ReadOnlySpan<byte> data, int maxBytes = MaxUncompressedBytes)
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

    public static byte[] Compress(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(data);
        return output.ToArray();
    }
}

internal sealed record DatasetRequest(
    int SchemaVersion, string RequestId, string Tenant, string Dataset, DatasetReplyTo Reply, DateTimeOffset RequestedAt, DatasetFilters Filters);

internal sealed record DatasetReplyTo(string Service);

internal sealed record DatasetFilters(
    DateOnly StartDate, DateOnly EndDate, string Direction, IReadOnlyList<string> FlightTypeCodes,
    IReadOnlyList<string> Statuses, IReadOnlyList<string> Resources);

internal sealed record DatasetReply<TData>(
    int SchemaVersion, string? RequestId, string? Tenant, string? Dataset, string? Status, DateTimeOffset? GeneratedAt,
    string? TenantTimeZone, int? Count, TData? Data, DatasetError? Error);

internal sealed record DatasetError(string Code, string? Message, bool Retryable, int? RetryAfterSeconds = null, IReadOnlyList<DatasetErrorDetail>? Details = null);

internal sealed record DatasetErrorDetail(string? Field, string? Code, string? Message);

// One row of the flights dataset: the same as GET /api/flights returned.
internal sealed record FlightDatasetRow(
    long? ArrivalId, long? DepartureId, string? ArrivalAirlineCode, string? ArrivalFlightNumber, string? DepartureAirlineCode,
    string? DepartureFlightNumber, string? ArrivalStatus, string? DepartureStatus, DateTimeOffset? Sta, DateTimeOffset? Eta,
    DateTimeOffset? Std, DateTimeOffset? Etd, string? Registration, string? OriginAirportCode, string? DestinationAirportCode,
    string? ArrivalTerminalCode, string? DepartureTerminalCode, string? ArrivalBaggageBelts, string? DepartureBaggageBelts,
    string? ArrivalParkPositions, string? DepartureParkPositions, string? ArrivalCountryType, string? DepartureCountryType,
    string? ArrivalAirlineIataCode, string? DepartureAirlineIataCode, string? PreviousAirportCode, string? NextAirportCode);

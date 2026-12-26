namespace Aero.Flight.Contracts.Datasets;

public static class DatasetNames
{
    public const string Flights = "flights";
    public const string Metadata = "metadata";
}

public static class DatasetServices
{
    public const string Fids = "fids";
    public const string Scanner = "scanner";
}

public static class DatasetStatuses
{
    public const string Completed = "completed";
    public const string Error = "error";
}

public static class DatasetMessageTypes
{
    public const string Reply = "dataset.reply";
    public const string Error = "dataset.error";
}

public static class DatasetErrorCodes
{
    public const string UnsupportedSchema = "unsupported_schema";
    public const string InvalidRequest = "invalid_request";
    public const string ValidationFailed = "validation_failed";
    public const string TenantNotFound = "tenant_not_found";
    public const string TenantInactive = "tenant_inactive";
    public const string NotAllowed = "not_allowed";
    public const string ResultTooLarge = "result_too_large";
    public const string Unavailable = "unavailable";
    public const string InternalError = "internal_error";
}

public static class DatasetDetailCodes
{
    public const string Required = "required";
    public const string Invalid = "invalid";
    public const string UnknownValue = "unknown_value";
    public const string Duplicate = "duplicate";
    public const string TooMany = "too_many";
    public const string RangeTooLong = "range_too_long";
    public const string EndBeforeStart = "end_before_start";
    public const string Mismatch = "mismatch";
    public const string NotSupported = "not_supported";
}

public static class DatasetResources
{
    public const string Gate = "Gate";
    public const string Belt = "Belt";
    public const string Counter = "Counter";
    public const string ParkPosition = "ParkPosition";

    public static readonly IReadOnlyList<string> All = [Gate, Belt, Counter, ParkPosition];
}

public static class MetadataDatasetNames
{
    public const string Airports = "airports";
    public const string Airlines = "airlines";
    public const string Countries = "countries";
    public const string Terminals = "terminals";
    public const string Gates = "gates";
    public const string Counters = "counters";
    public const string ArrivalBelts = "arrivalbelts";
    public const string DepartureBelts = "departurebelts";
    public const string ParkPositions = "parkpositions";

    public static readonly IReadOnlyList<string> All =
        [Airports, Airlines, Countries, Terminals, Gates, Counters, ArrivalBelts, DepartureBelts, ParkPositions];
}

public static class DatasetLimits
{
    public const int SchemaVersion = 1;
    public const int MaxRangeDays = 3;
    public const int MaxStatuses = 20;
    public const int MaxNames = 20;
    public const int MaxFlightRows = 1000;
    public const int MaxCompressedBytes = 1024 * 1024;
    public const int MaxUncompressedBytes = 8 * 1024 * 1024;
    public const string DefaultFlightTypeCode = "J";
    public static readonly TimeSpan RequestTtl = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ReplyTtl = TimeSpan.FromMinutes(5);
}

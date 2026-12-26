namespace Aero.Flight.Contracts.Topology;

public static class QueueNames
{
    public const string AeroFidsFlightUpdates = "aerofids.flight-updates";
    public const string AeroFidsMetadataUpdates = "aerofids.metadata-updates";
    public const string AeroFlightCommandQueue = "aeroflight.command-queue";

    /// <summary>Where Flight listens for dataset requests.</summary>
    public const string AeroFlightDatasetRequestQueue = "aeroflight.dataset-request-queue";

    /// <summary>The dataset replies for FIDS, bound with "fids.*".</summary>
    public const string AeroFidsDatasetReplies = "aerofids.dataset-replies";

    /// <summary>The dataset replies for the Scanner, bound with "scanner.*".</summary>
    public const string AeroScannerDatasetReplies = "aeroscanner.dataset-replies";
}

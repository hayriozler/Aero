namespace Aero.Scanner.Domain.Aggregates.Tracking;

// All of these are stored by name, so a member may be added anywhere but never renamed.

/// <summary>Where a tracking event came from. With the source key it identifies the fact.</summary>
public enum TrackingSource { Scan, Bsm, Bpm, Bum, Bhs, Manual, System }

/// <summary>What happened to the bag.</summary>
public enum TrackingEventType
{
    Accepted, Screened, Sorted, Containerised, RemovedFromContainer, LoadedOnAircraft, NotLoaded, Offloaded, UnloadedFromAircraft,
    TransferDelivered, TransferAcquired, DeliveredToArrivals, HandedToPassenger, Seen, NotSeen, Voided,
    // What a message said, which is not a scan of the bag.
    BsmReceived, BsmChanged, BsmDeleted, UnloadRequested
}

/// <summary>How far <see cref="BagTrackingEvent.OccurredAtUtc"/> can be trusted. ReceiptOnly: it is when the system learned of it.</summary>
public enum TimeQuality { Device, Corrected, Message, ReceiptOnly }

/// <summary>Live: recorded as it happened. Replay: from a stored message, later. Legacy: copied from the old bag event tables.</summary>
public enum EventOrigin { Live, Replay, Legacy }

/// <summary>Departure or arrival. An event is one of the two; a tracking point may serve both.</summary>
public enum TrackingDirection { Departure, Arrival, Both }

/// <summary>The Resolution 753 tracking point a tracking point stands for.</summary>
public enum TrackingStage { None, Acceptance, Load, Transfer, Arrival }

public enum TrackingPointType
{
    CheckIn, BagDrop, Screening, Sorter, MakeUp, ContainerBuild, Aircraft, ArrivalUnload, TransferExchange, ClaimBelt, SpecialClaim
}

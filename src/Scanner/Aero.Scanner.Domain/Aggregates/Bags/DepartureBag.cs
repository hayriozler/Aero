using Aero.Scanner.Domain.Enums;
using Aero.Scanner.Domain.Interfaces;
using Aero.Shared.Domain;

namespace Aero.Scanner.Domain.Aggregates.Bags;

public sealed class DepartureBag : Entity<long>, IBag
{
    private IReadOnlyList<IBagEvent> _bagHistory = [];
    private DepartureBag() { }

    public static DepartureBag Create(
        int flightPassengerId,
        char? ackRequest,
        bool authorityToLoad,
        bool authorityToTransport,
        char sourceIndicator,
        string? sourceAirportCode,
        string bagTagNumber,
        string destination,
        bool isOnward,
        BaggageClass clazz) => new()
        {
            FlightPassengerId = flightPassengerId,
            AckRequest = ackRequest,
            AuthorityToLoad = authorityToLoad,
            AuthorityToTransport = authorityToTransport,
            SourceIndicator = sourceIndicator,
            SourceAirportCode = sourceAirportCode,
            TagNumber = bagTagNumber,
            Destination = destination,
            IsOnward = isOnward,
            Class = clazz,
            UpdatedAt = DateTime.UtcNow
        };

    public bool AuthorityToLoad { get; private set; } = true;
    public char? AckRequest { get; private set; }
    public bool AuthorityToTransport { get; private set; } = true;
    public char? WeightIndicator { get; private set; }
    public string? CheckedWeight { get; private set; }
    public OffloadReason? OffloadReason { get; private set; }
    public BaggageClass Class { get; private set; }
    public int? ContainerId { get; private set; }
    public string? RushReason { get; private set; }
    public DepartureBaggageStatus DepartureBaggageStatus { get; private set; } = DepartureBaggageStatus.Waiting;
    public bool IsPassengerBoarded { get; set; } = false;
    public bool IsOnward { get; set; } = false;
    public string Destination { get; private set; } = string.Empty;
    public DepartureFlightPassenger FlightPassenger { get; private set; } = default!;

    public int FlightPassengerId { get; private set; }

    public string TagNumber { get; private set; } = default!;

    public char SourceIndicator { get; private set; }

    public string? SourceAirportCode { get; private set; }

    public int? HhtId { get; private set; }
    public string? UserName { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public bool IsDeleted { get; private set; } = false;
    public void AddEvent(IBagEvent bagEvent) => _bagHistory = [.. _bagHistory, bagEvent];
    public IReadOnlyList<IBagEvent> BagEvents => _bagHistory;
    public void SetDelete() => IsDeleted = true;

    // The event ids of the baggage messages (from the text message parser) that were applied to the bag.
    public const string BsmEventId = "BSM_RECEIVED";
    public const string BsmChangeEventId = "BSM_CHG_RECEIVED";
    public const string BsmDeleteEventId = "BSM_DEL_RECEIVED";
    public const string BumEventId = "BUM_RECEIVED";

    /// <summary>
    /// Applies a BSM or BSM CHG. The data of the message is set; the operational status (loaded, sorted...) is left as it is, except
    /// that a bag the message had deleted becomes waiting again. Applying the same message twice gives the same bag.
    /// </summary>
    public void ApplyBaggageMessage(char? ackRequest, bool authorityToLoad, bool authorityToTransport, char? sourceIndicator,
        string? sourceAirportCode, string destination, bool isOnward, BaggageClass bagClass)
    {
        AckRequest = ackRequest;
        AuthorityToLoad = authorityToLoad;
        AuthorityToTransport = authorityToTransport;
        if (sourceIndicator is { } indicator) SourceIndicator = indicator;
        if (!string.IsNullOrEmpty(sourceAirportCode)) SourceAirportCode = sourceAirportCode;
        if (!string.IsNullOrEmpty(destination)) Destination = destination;
        IsOnward = isOnward;
        Class = bagClass;
        if (IsDeleted || DepartureBaggageStatus == DepartureBaggageStatus.Deleted)
        {
            IsDeleted = false;
            DepartureBaggageStatus = DepartureBaggageStatus.Waiting;
        }
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Applies a BSM DEL: the bag is deleted.</summary>
    public void ApplyDeleteMessage()
    {
        IsDeleted = true;
        DepartureBaggageStatus = DepartureBaggageStatus.Deleted;
        ContainerId = null;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>Applies a BUM: the bag is unloaded, unless it is already off, deleted, cancelled or transferred. False when nothing changed.</summary>
    public bool ApplyUnloadMessage()
    {
        if (!CanUnload)
            return false;
        DepartureBaggageStatus = DepartureBaggageStatus.UnLoaded;
        ContainerId = null;
        UpdatedAt = DateTime.UtcNow;
        return true;
    }

    // The event ids and the status values the unload and force load operations write.
    public const string UnloadEventId = "UNLOAD";
    public const string ForceLoadEventId = "FORCE_LOAD";
    public const string LoadEventId = "LOAD";

    /// <summary>A bag that is not on the aircraft (or was taken off) can be loaded, when it has authority to load.</summary>
    public bool CanLoad => AuthorityToLoad && CanForceLoad;

    /// <summary>Loads the bag onto the flight. Returns the event to persist; check <see cref="CanLoad"/> first.</summary>
    public DepartureBagEvent Load(int? hhtId, string? userName)
    {
        if (!CanLoad)
            throw new InvalidOperationException($"Bag {TagNumber} is {DepartureBaggageStatus} and cannot be loaded.");
        DepartureBaggageStatus = DepartureBaggageStatus.Loaded;
        Touch(hhtId, userName);
        return DepartureBagEvent.Create(this, null, LoadEventId, hhtId, userName);
    }

    /// <summary>A bag can be taken off unless it is already off, deleted, cancelled or transferred to another flight.</summary>
    public bool CanUnload => !IsDeleted && DepartureBaggageStatus is not
        (DepartureBaggageStatus.UnLoaded or DepartureBaggageStatus.Deleted
         or DepartureBaggageStatus.Cancelled or DepartureBaggageStatus.Transferred);

    /// <summary>A bag that is not on the aircraft (or was taken off) can be force loaded.</summary>
    public bool CanForceLoad => !IsDeleted && DepartureBaggageStatus is
        (DepartureBaggageStatus.Unknown or DepartureBaggageStatus.Waiting or DepartureBaggageStatus.Sorted
         or DepartureBaggageStatus.ToBeOffload or DepartureBaggageStatus.UnLoaded);

    /// <summary>Takes the bag off the flight. Returns the event to persist; check <see cref="CanUnload"/> first.</summary>
    public DepartureBagEvent Unload(int? hhtId, string? userName)
    {
        if (!CanUnload)
            throw new InvalidOperationException($"Bag {TagNumber} is {DepartureBaggageStatus} and cannot be unloaded.");
        DepartureBaggageStatus = DepartureBaggageStatus.UnLoaded;
        ContainerId = null;
        Touch(hhtId, userName);
        return DepartureBagEvent.Create(this, null, UnloadEventId, hhtId, userName);
    }

    /// <summary>Marks the bag as force loaded for the given reason code. Check <see cref="CanForceLoad"/> first.</summary>
    public DepartureBagEvent ForceLoad(string reasonCode, int? hhtId, string? userName)
    {
        if (!CanForceLoad)
            throw new InvalidOperationException($"Bag {TagNumber} is {DepartureBaggageStatus} and cannot be force loaded.");
        DepartureBaggageStatus = DepartureBaggageStatus.ForceLoaded;
        Touch(hhtId, userName);
        return DepartureBagEvent.Create(this, null, ForceLoadEventId, hhtId, userName, reasonCode);
    }

    private void Touch(int? hhtId, string? userName)
    {
        HhtId = hhtId;
        UserName = userName;
        UpdatedAt = DateTime.UtcNow;
    }

    //public Result Offload(OffloadReason reason, string operatorId, string deviceId, Location location, DateTime timestamp)
    //{
    //    if (Status == BagStatus.Offloaded)
    //        return Result.Failure("Bag is already offloaded.");

    //    //var previous = Status;
    //    Status = BagStatus.Offloaded;
    //    OffloadReason = reason;
    //    _bagHistory.Add(new BagEvent(TagNumber, ScanType.Offload, location, deviceId, operatorId, timestamp));
    //    return Result.Success();
    //}

    ////public Result Transfer(FlightKey toFlight)
    ////{
    ////    if (Status == BagStatus.Transferred)
    ////        return Result.Failure("Bag is already transferred.");

    ////    //var previous = Status;
    ////    Status = BagStatus.Transferred;
    ////    IsOnward = true;
    ////    InboundFlightKey = FlightKey;
    ////    FlightKey = toFlight;
    ////    UpdatedAt = DateTime.UtcNow;
    ////    return Result.Success();
    ////}

    //public void UpsertFromBsm(Weight weight, int? passengerId, BaggageClass baggageClass)
    //{
    //    Weight = weight;
    //    if (passengerId.HasValue) PassengerId = passengerId;
    //    Class = baggageClass;
    //}

}

namespace Dispatch.Api.Domain;

/// <summary>
/// Aggregate root. ALL dispatch rules live here so they can be unit-tested without a database or HTTP.
///
/// Driver-change rules (the "sick driver" vs "In Transit" conflict):
///   Pending    -> assign (any dispatcher)
///   Assigned   -> reassign (any dispatcher, reason required, previous driver kept in history)
///   In Transit -> locked for dispatchers; a SUPERVISOR may hand over ONLY if the current driver is
///                 unavailable, with a reason (recorded as a Handover event so support can notify the customer)
///   Delivered  -> locked for everyone
/// </summary>
public class Delivery
{
    public const int DestinationMinLength = 5;
    public const int DestinationMaxLength = 200;
    public const int ReasonMinLength = 3;
    public const int ReasonMaxLength = 250;
    public static readonly TimeSpan MaxPromiseHorizon = TimeSpan.FromDays(7);

    private readonly List<DeliveryHistoryEntry> _history = new();

    private Delivery() { }

    private Delivery(string destination, DateTime promisedAt, DateTime now, int id)
    {
        Id = id;
        Destination = destination;
        PromisedAt = promisedAt;
        Status = DeliveryStatus.Pending;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public int Id { get; private set; }
    public string Destination { get; private set; } = string.Empty;
    public DateTime PromisedAt { get; private set; }
    public DeliveryStatus Status { get; private set; }
    public int? AssignedDriverId { get; private set; }
    public Driver? AssignedDriver { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public DateTime? DeliveredAt { get; private set; }

    /// <summary>Optimistic concurrency token. Incremented on every change; the client must send the version it saw.</summary>
    public int Version { get; private set; }

    public IReadOnlyCollection<DeliveryHistoryEntry> History => _history;

    public string Reference => FormatReference(Id);

    // ------------------------------------------------------------------ factory

    public static Result<Delivery> Create(string? destination, DateTime promisedAtUtc, Actor actor, DateTime now)
    {
        var dest = destination?.Trim();
        if (string.IsNullOrEmpty(dest) || dest.Length < DestinationMinLength || dest.Length > DestinationMaxLength)
            return Errors.DestinationRequired;
        if (promisedAtUtc <= now)
            return Errors.PromisedTimeInPast;
        if (promisedAtUtc > now + MaxPromiseHorizon)
            return Errors.PromisedTimeTooFar;

        var delivery = new Delivery(dest, promisedAtUtc, now, id: 0);
        delivery.AddHistory(HistoryEventType.Created, null, DeliveryStatus.Pending, null, null, null, actor, now);
        return delivery;
    }

    /// <summary>Seed/test factory: skips the "promised time must be in the future" rule so late deliveries can be seeded.</summary>
    internal static Delivery CreateUnchecked(string destination, DateTime promisedAtUtc, Actor actor, DateTime now, int id = 0)
    {
        var delivery = new Delivery(destination, promisedAtUtc, now, id);
        delivery.AddHistory(HistoryEventType.Created, null, DeliveryStatus.Pending, null, null, null, actor, now);
        return delivery;
    }

    // ------------------------------------------------------------------ driver assignment

    public Result AssignDriver(Driver driver, string? reason, Actor actor, DateTime now)
    {
        EnsureDriverLoaded();
        var normalizedReason = NormalizeReason(reason);
        if (normalizedReason.Length > ReasonMaxLength) return Errors.ReasonTooLong;

        HistoryEventType eventType;
        switch (Status)
        {
            case DeliveryStatus.Delivered:
                return Errors.DeliveryAlreadyDelivered;

            case DeliveryStatus.Pending:
                eventType = HistoryEventType.Assigned;
                break;

            case DeliveryStatus.Assigned:
                if (AssignedDriverId == driver.Id) return Errors.SameDriver(driver.Name);
                if (!HasValidReason(normalizedReason)) return Errors.ReasonRequired("reassigning a delivery");
                eventType = HistoryEventType.Reassigned;
                break;

            case DeliveryStatus.InTransit:
                if (!actor.IsSupervisor) return Errors.InTransitLocked;
                if (AssignedDriverId == driver.Id) return Errors.SameDriver(driver.Name);
                if (AssignedDriver is { IsAvailable: true }) return Errors.HandoverNotNeeded(AssignedDriver.Name);
                if (!HasValidReason(normalizedReason)) return Errors.ReasonRequired("handing over an in-transit delivery");
                eventType = HistoryEventType.Handover;
                break;

            default:
                throw new InvalidOperationException($"Unknown status {Status}");
        }

        if (!driver.IsAvailable) return Errors.DriverUnavailable(driver.Name);

        var previousDriver = AssignedDriver;
        var fromStatus = Status;

        AssignedDriver = driver;
        AssignedDriverId = driver.Id;
        if (Status == DeliveryStatus.Pending) Status = DeliveryStatus.Assigned;

        driver.RecordAssignment();
        AddHistory(eventType, fromStatus, Status, previousDriver, driver, EmptyToNull(normalizedReason), actor, now);
        Touch(now);
        return Result.Ok();
    }

    /// <summary>Takes the driver off an Assigned delivery and puts it back in the Pending queue.</summary>
    public Result Unassign(string? reason, Actor actor, DateTime now)
    {
        EnsureDriverLoaded();
        if (Status != DeliveryStatus.Assigned) return Errors.NothingToUnassign;

        var normalizedReason = NormalizeReason(reason);
        if (normalizedReason.Length > ReasonMaxLength) return Errors.ReasonTooLong;
        if (!HasValidReason(normalizedReason)) return Errors.ReasonRequired("unassigning a driver");

        var previousDriver = AssignedDriver;
        AssignedDriver = null;
        AssignedDriverId = null;
        Status = DeliveryStatus.Pending;

        AddHistory(HistoryEventType.Unassigned, DeliveryStatus.Assigned, DeliveryStatus.Pending, previousDriver, null, normalizedReason, actor, now);
        Touch(now);
        return Result.Ok();
    }

    // ------------------------------------------------------------------ status

    /// <summary>
    /// Forward-only state machine. Because it never moves backwards, an old/delayed "In Transit"
    /// update can never overwrite a newer "Delivered".
    /// </summary>
    public Result ChangeStatus(DeliveryStatus target, Actor actor, DateTime now)
    {
        EnsureDriverLoaded();
        if (target == Status) return Errors.StatusUnchanged(Status);

        var allowed = (Status, target) switch
        {
            (DeliveryStatus.Assigned, DeliveryStatus.InTransit) => true,
            (DeliveryStatus.InTransit, DeliveryStatus.Delivered) => true,
            _ => false
        };
        if (!allowed) return Errors.InvalidTransition(Status, target);

        if (target == DeliveryStatus.InTransit && AssignedDriver is { IsAvailable: false })
            return Errors.CannotStartWithUnavailableDriver(AssignedDriver.Name);

        var from = Status;
        Status = target;
        if (target == DeliveryStatus.Delivered) DeliveredAt = now;

        AddHistory(HistoryEventType.StatusChanged, from, target, AssignedDriver, AssignedDriver, null, actor, now);
        Touch(now);
        return Result.Ok();
    }

    // ------------------------------------------------------------------ helpers

    public static string FormatReference(int id) => $"DLV-{id:0000}";

    public static string FormatStatus(DeliveryStatus status) => status switch
    {
        DeliveryStatus.InTransit => "In Transit",
        _ => status.ToString()
    };

    private void AddHistory(HistoryEventType type, DeliveryStatus? from, DeliveryStatus? to,
        Driver? fromDriver, Driver? toDriver, string? reason, Actor actor, DateTime now) =>
        _history.Add(new DeliveryHistoryEntry(type, from, to, fromDriver, toDriver, reason, actor, now));

    private void Touch(DateTime now)
    {
        UpdatedAt = now;
        Version++;
    }

    private void EnsureDriverLoaded()
    {
        if (AssignedDriverId is not null && AssignedDriver is null)
            throw new InvalidOperationException("AssignedDriver must be loaded (Include) before changing a delivery.");
    }

    private static string NormalizeReason(string? reason) => reason?.Trim() ?? string.Empty;
    private static bool HasValidReason(string reason) => reason.Length >= ReasonMinLength;
    private static string? EmptyToNull(string value) => value.Length == 0 ? null : value;
}

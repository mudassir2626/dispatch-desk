namespace Dispatch.Api.Domain;

/// <summary>
/// Append-only timeline of one delivery (assignment + status changes).
/// Deliberately not a generic audit system: names are snapshotted so history stays readable
/// even if a driver or user is renamed later.
/// </summary>
public class DeliveryHistoryEntry
{
    private DeliveryHistoryEntry() { }

    internal DeliveryHistoryEntry(
        HistoryEventType eventType,
        DeliveryStatus? fromStatus,
        DeliveryStatus? toStatus,
        Driver? fromDriver,
        Driver? toDriver,
        string? reason,
        Actor actor,
        DateTime occurredAt)
    {
        EventType = eventType;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        FromDriverId = fromDriver?.Id;
        FromDriverName = fromDriver?.Name;
        ToDriverId = toDriver?.Id;
        ToDriverName = toDriver?.Name;
        Reason = reason;
        PerformedByUserId = actor.UserId;
        PerformedByName = actor.Name;
        PerformedByRole = actor.Role;
        OccurredAt = occurredAt;
    }

    public long Id { get; private set; }
    public int DeliveryId { get; private set; }
    public HistoryEventType EventType { get; private set; }
    public DeliveryStatus? FromStatus { get; private set; }
    public DeliveryStatus? ToStatus { get; private set; }
    public int? FromDriverId { get; private set; }
    public string? FromDriverName { get; private set; }
    public int? ToDriverId { get; private set; }
    public string? ToDriverName { get; private set; }
    public string? Reason { get; private set; }
    public int PerformedByUserId { get; private set; }
    public string PerformedByName { get; private set; } = string.Empty;
    public UserRole PerformedByRole { get; private set; }
    public DateTime OccurredAt { get; private set; }

    public string Describe() => EventType switch
    {
        HistoryEventType.Created => "Delivery created",
        HistoryEventType.Assigned => $"Assigned to {ToDriverName}",
        HistoryEventType.Reassigned => $"Reassigned from {FromDriverName} to {ToDriverName}",
        HistoryEventType.Handover => $"In-transit handover from {FromDriverName} to {ToDriverName}",
        HistoryEventType.Unassigned => $"Unassigned from {FromDriverName}",
        HistoryEventType.StatusChanged =>
            $"Status changed: {Delivery.FormatStatus(FromStatus!.Value)} → {Delivery.FormatStatus(ToStatus!.Value)}",
        _ => EventType.ToString()
    };
}

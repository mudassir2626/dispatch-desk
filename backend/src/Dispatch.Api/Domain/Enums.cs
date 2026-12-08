namespace Dispatch.Api.Domain;

/// <summary>Lifecycle of a delivery. Status only moves forward (Assigned -> Pending via "unassign" is the one exception).</summary>
public enum DeliveryStatus
{
    Pending,
    Assigned,
    InTransit,
    Delivered
}

public enum DriverAvailability
{
    Available,
    Unavailable
}

/// <summary>Roles taken from the stakeholder notes.</summary>
public enum UserRole
{
    /// <summary>Operations staff on the dispatch desk: assign, reassign, update status.</summary>
    Dispatcher,

    /// <summary>Dispatch supervisor / operations manager: everything a dispatcher can do, plus driver availability and in-transit handover.</summary>
    Supervisor,

    /// <summary>Customer support: read-only view of board and history.</summary>
    Support
}

public enum HistoryEventType
{
    Created,
    Assigned,
    Reassigned,
    Unassigned,
    Handover,
    StatusChanged
}

/// <summary>Derived (never stored) timeliness of a delivery.</summary>
public enum Timeliness
{
    OnTime,
    AtRisk,
    Late,
    DeliveredOnTime,
    DeliveredLate
}

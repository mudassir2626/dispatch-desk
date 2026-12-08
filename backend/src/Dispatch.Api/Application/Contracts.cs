using System.ComponentModel.DataAnnotations;
using Dispatch.Api.Domain;

namespace Dispatch.Api.Application;

// ============================================================== requests (validated by [ApiController] -> 400)

public sealed class CreateDeliveryRequest
{
    [Required(ErrorMessage = "Destination is required.")]
    [StringLength(Delivery.DestinationMaxLength, MinimumLength = Delivery.DestinationMinLength,
        ErrorMessage = "Destination must be between {2} and {1} characters.")]
    public string? Destination { get; set; }

    /// <summary>ISO-8601 with offset, e.g. 2026-12-08T15:30:00Z. Stored as UTC.</summary>
    [Required(ErrorMessage = "Promised time is required.")]
    public DateTimeOffset? PromisedAt { get; set; }
}

public sealed class AssignDriverRequest
{
    [Required(ErrorMessage = "Please select a driver.")]
    [Range(1, int.MaxValue, ErrorMessage = "Please select a driver.")]
    public int? DriverId { get; set; }

    /// <summary>Optional for a first assignment; required (min 3 chars) for reassignment and handover.</summary>
    [StringLength(Delivery.ReasonMaxLength, ErrorMessage = "Reason must be at most {1} characters.")]
    public string? Reason { get; set; }

    /// <summary>The Version the operator saw. A mismatch means someone else changed the delivery -> 409.</summary>
    [Required(ErrorMessage = "ExpectedVersion is required.")]
    [Range(0, int.MaxValue)]
    public int? ExpectedVersion { get; set; }
}

public sealed class UnassignRequest
{
    [Required(ErrorMessage = "A reason is required when unassigning.")]
    [StringLength(Delivery.ReasonMaxLength, MinimumLength = Delivery.ReasonMinLength,
        ErrorMessage = "Reason must be between {2} and {1} characters.")]
    public string? Reason { get; set; }

    [Required(ErrorMessage = "ExpectedVersion is required.")]
    [Range(0, int.MaxValue)]
    public int? ExpectedVersion { get; set; }
}

public sealed class ChangeStatusRequest
{
    [Required(ErrorMessage = "Status is required.")]
    [EnumDataType(typeof(DeliveryStatus))]
    public DeliveryStatus? Status { get; set; }

    [Required(ErrorMessage = "ExpectedVersion is required.")]
    [Range(0, int.MaxValue)]
    public int? ExpectedVersion { get; set; }
}

public sealed class SetAvailabilityRequest
{
    [Required(ErrorMessage = "Availability is required.")]
    [EnumDataType(typeof(DriverAvailability))]
    public DriverAvailability? Availability { get; set; }

    [Required(ErrorMessage = "ExpectedVersion is required.")]
    [Range(0, int.MaxValue)]
    public int? ExpectedVersion { get; set; }
}

// ============================================================== responses

public sealed record DriverSummaryDto(int Id, string Name, DriverAvailability Availability);

public sealed record FlagDto(string Code, string Label, string Severity);

/// <summary>What the CURRENT user may do with this delivery right now (role + status). The UI only shows these buttons; the API still re-checks everything.</summary>
public sealed record DeliveryActionsDto(
    bool CanAssign,
    bool CanReassign,
    bool CanHandover,
    bool CanUnassign,
    bool CanStartTrip,
    bool CanMarkDelivered,
    string? DriverChangeBlockedReason);

public sealed record DeliveryDto(
    int Id,
    string Reference,
    string Destination,
    DateTime PromisedAt,
    DeliveryStatus Status,
    string StatusLabel,
    DriverSummaryDto? Driver,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? DeliveredAt,
    int Version,
    Timeliness Timeliness,
    int MinutesToPromise,
    IReadOnlyList<FlagDto> Flags,
    int Priority,
    DeliveryActionsDto Actions);

public sealed record BoardSummaryDto(
    int Late,
    int AtRisk,
    int NeedsAttention,
    int Pending,
    int Assigned,
    int InTransit,
    int DeliveredLast24h);

public sealed record BoardDto(DateTime ServerTime, BoardSummaryDto Summary, IReadOnlyList<DeliveryDto> Deliveries);

public sealed record HistoryEntryDto(
    long Id,
    HistoryEventType EventType,
    string Description,
    DeliveryStatus? FromStatus,
    DeliveryStatus? ToStatus,
    string? FromDriverName,
    string? ToDriverName,
    string? Reason,
    string PerformedBy,
    UserRole PerformedByRole,
    DateTime OccurredAt);

public sealed record DriverDto(
    int Id,
    string Name,
    string? Phone,
    DriverAvailability Availability,
    DateTime AvailabilityChangedAt,
    int ActiveDeliveries,
    int Version);

public sealed record UserDto(int Id, string Name, UserRole Role);

public sealed record PermissionsDto(bool CanDispatch, bool CanManageDrivers, bool CanHandover, bool CanResetDemo);

public sealed record MeDto(int Id, string Name, UserRole Role, PermissionsDto Permissions);

public sealed class DispatchOptions
{
    /// <summary>A delivery due within this many minutes is "at risk".</summary>
    public int AtRiskWindowMinutes { get; set; } = 30;
}

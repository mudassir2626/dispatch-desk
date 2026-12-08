namespace Dispatch.Api.Domain;

public enum ErrorKind
{
    Validation,     // 400
    Forbidden,      // 403
    NotFound,       // 404
    Conflict,       // 409 - someone else changed the data first
    BusinessRule    // 422 - request is valid but breaks a dispatch rule
}

public sealed record DomainError(string Code, string Message, ErrorKind Kind);

public class Result
{
    protected Result(DomainError? error) => Error = error;

    public DomainError? Error { get; }
    public bool IsSuccess => Error is null;

    public static Result Ok() => new(null);
    public static Result Fail(DomainError error) => new(error);

    public static implicit operator Result(DomainError error) => Fail(error);
}

public sealed class Result<T> : Result
{
    private Result(T? value, DomainError? error) : base(error) => Value = value;

    public T? Value { get; }

    public static Result<T> Ok(T value) => new(value, null);
    public static new Result<T> Fail(DomainError error) => new(default, error);

    public static implicit operator Result<T>(DomainError error) => Fail(error);
    public static implicit operator Result<T>(T value) => Ok(value);
}

/// <summary>All business errors in one place so codes and messages stay consistent.</summary>
public static class Errors
{
    public static DomainError DeliveryNotFound(int id) =>
        new("DELIVERY_NOT_FOUND", $"Delivery {Delivery.FormatReference(id)} was not found.", ErrorKind.NotFound);

    public static DomainError DriverNotFound(int id) =>
        new("DRIVER_NOT_FOUND", $"Driver #{id} was not found.", ErrorKind.NotFound);

    public static DomainError DriverUnavailable(string driverName) =>
        new("DRIVER_UNAVAILABLE", $"{driverName} is unavailable and cannot be assigned. Please pick an available driver.", ErrorKind.BusinessRule);

    public static DomainError SameDriver(string driverName) =>
        new("SAME_DRIVER", $"{driverName} is already assigned to this delivery.", ErrorKind.BusinessRule);

    public static readonly DomainError DeliveryAlreadyDelivered =
        new("DELIVERY_COMPLETED", "This delivery is already Delivered and can no longer be changed.", ErrorKind.BusinessRule);

    public static readonly DomainError InTransitLocked =
        new("DELIVERY_IN_TRANSIT_LOCKED",
            "This delivery is In Transit, so its driver cannot be changed (the customer may already have been notified). " +
            "If the driver is unavailable, ask a supervisor to perform a handover.",
            ErrorKind.BusinessRule);

    public static DomainError HandoverNotNeeded(string driverName) =>
        new("HANDOVER_NOT_ALLOWED",
            $"In-transit handover is only allowed when the current driver is unavailable. {driverName} is still available.",
            ErrorKind.BusinessRule);

    public static DomainError ReasonRequired(string action) =>
        new("REASON_REQUIRED", $"A reason (at least {Delivery.ReasonMinLength} characters) is required when {action}.", ErrorKind.Validation);

    public static readonly DomainError ReasonTooLong =
        new("REASON_TOO_LONG", $"Reason must be at most {Delivery.ReasonMaxLength} characters.", ErrorKind.Validation);

    public static readonly DomainError NothingToUnassign =
        new("NOTHING_TO_UNASSIGN", "Only an Assigned delivery can be unassigned. Pending deliveries have no driver; In Transit deliveries are locked.", ErrorKind.BusinessRule);

    public static DomainError StatusUnchanged(DeliveryStatus status) =>
        new("STATUS_UNCHANGED", $"The delivery is already {Delivery.FormatStatus(status)}.", ErrorKind.BusinessRule);

    public static DomainError InvalidTransition(DeliveryStatus from, DeliveryStatus to) =>
        new("INVALID_STATUS_TRANSITION",
            $"Cannot change status from {Delivery.FormatStatus(from)} to {Delivery.FormatStatus(to)}. " +
            "Status only moves forward: Pending → Assigned → In Transit → Delivered (use Assign / Unassign to move between Pending and Assigned).",
            ErrorKind.BusinessRule);

    public static DomainError CannotStartWithUnavailableDriver(string driverName) =>
        new("DRIVER_UNAVAILABLE", $"{driverName} is unavailable, so the trip cannot start. Reassign the delivery first.", ErrorKind.BusinessRule);

    public static readonly DomainError DestinationRequired =
        new("DESTINATION_INVALID", $"Destination is required ({Delivery.DestinationMinLength}-{Delivery.DestinationMaxLength} characters).", ErrorKind.Validation);

    public static readonly DomainError PromisedTimeInPast =
        new("PROMISED_TIME_IN_PAST", "Promised delivery time must be in the future.", ErrorKind.Validation);

    public static readonly DomainError PromisedTimeTooFar =
        new("PROMISED_TIME_TOO_FAR", "Promised delivery time must be within the next 7 days.", ErrorKind.Validation);

    public static DomainError AvailabilityUnchanged(string driverName, DriverAvailability availability) =>
        new("AVAILABILITY_UNCHANGED", $"{driverName} is already {availability}.", ErrorKind.BusinessRule);

    public static readonly DomainError ConcurrencyConflict =
        new("CONCURRENCY_CONFLICT",
            "Someone else changed this record a moment ago. The screen has been refreshed - please review and try again.",
            ErrorKind.Conflict);
}

namespace Dispatch.Api.Domain;

public class Driver
{
    private Driver() { }

    /// <param name="id">Only set by unit tests; leave 0 so the database generates it.</param>
    public Driver(string name, string? phone, DriverAvailability availability, DateTime now, int id = 0)
    {
        Id = id;
        Name = name;
        Phone = phone;
        Availability = availability;
        AvailabilityChangedAt = now;
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public DriverAvailability Availability { get; private set; }
    public DateTime AvailabilityChangedAt { get; private set; }

    /// <summary>Optimistic concurrency token.</summary>
    public int Version { get; private set; }

    public bool IsAvailable => Availability == DriverAvailability.Available;

    public Result SetAvailability(DriverAvailability availability, DateTime now)
    {
        if (availability == Availability)
            return Errors.AvailabilityUnchanged(Name, availability);

        Availability = availability;
        AvailabilityChangedAt = now;
        Version++;
        return Result.Ok();
    }

    /// <summary>
    /// Bumps the version when the driver receives a delivery, so the database rejects an assignment
    /// that raced with an availability change (the driver row is updated with "WHERE Version = @old").
    /// </summary>
    internal void RecordAssignment() => Version++;
}

using Dispatch.Api.Domain;

namespace Dispatch.Tests;

internal static class TestData
{
    public static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);

    public static readonly Actor Dispatcher = new(1, "Sara Khan", UserRole.Dispatcher);
    public static readonly Actor Supervisor = new(3, "Ahmed Raza", UserRole.Supervisor);

    public static Driver AvailableDriver(int id, string name = "Ali Hassan") =>
        new(name, null, DriverAvailability.Available, Now, id);

    public static Driver UnavailableDriver(int id, string name = "Usman Tariq") =>
        new(name, null, DriverAvailability.Unavailable, Now, id);

    public static Delivery PendingDelivery(int promisedInMinutes = 120) =>
        Delivery.CreateUnchecked("Plot 22, Block 5, Clifton, Karachi", Now.AddMinutes(promisedInMinutes), Dispatcher, Now, id: 1);

    public static Delivery AssignedDelivery(Driver driver, int promisedInMinutes = 120)
    {
        var d = PendingDelivery(promisedInMinutes);
        Assert.True(d.AssignDriver(driver, null, Dispatcher, Now).IsSuccess);
        return d;
    }

    public static Delivery InTransitDelivery(Driver driver, int promisedInMinutes = 120)
    {
        var d = AssignedDelivery(driver, promisedInMinutes);
        Assert.True(d.ChangeStatus(DeliveryStatus.InTransit, Dispatcher, Now).IsSuccess);
        return d;
    }
}

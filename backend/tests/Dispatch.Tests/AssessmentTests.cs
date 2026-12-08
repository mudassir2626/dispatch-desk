using Dispatch.Api.Domain;
using static Dispatch.Tests.TestData;

namespace Dispatch.Tests;

/// <summary>"A delivery is late if it has not been delivered by its promised time" + at-risk / attention flags.</summary>
public class AssessmentTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    [Fact]
    public void Not_delivered_after_promised_time_is_late_and_sorted_first()
    {
        var delivery = PendingDelivery(promisedInMinutes: 10);

        var a = DeliveryAssessor.Assess(delivery, Now.AddMinutes(25), Window);

        Assert.Equal(Timeliness.Late, a.Timeliness);
        Assert.Equal(0, a.Priority);
        Assert.Contains(a.Flags, f => f.Code == "LATE");
    }

    [Fact]
    public void Delivered_after_promised_time_is_delivered_late_not_late()
    {
        var delivery = InTransitDelivery(AvailableDriver(1), promisedInMinutes: 10);
        delivery.ChangeStatus(DeliveryStatus.Delivered, Dispatcher, Now.AddMinutes(20));

        var a = DeliveryAssessor.Assess(delivery, Now.AddMinutes(60), Window);

        Assert.Equal(Timeliness.DeliveredLate, a.Timeliness);
        Assert.DoesNotContain(a.Flags, f => f.Code == "LATE");
    }

    [Fact]
    public void Due_within_the_window_is_at_risk()
    {
        var delivery = PendingDelivery(promisedInMinutes: 20);

        var a = DeliveryAssessor.Assess(delivery, Now, Window);

        Assert.Equal(Timeliness.AtRisk, a.Timeliness);
        Assert.Contains(a.Flags, f => f.Code == "DUE_SOON");
        Assert.Contains(a.Flags, f => f.Code == "NO_DRIVER");
    }

    [Fact]
    public void Plenty_of_time_is_on_time()
    {
        var a = DeliveryAssessor.Assess(PendingDelivery(promisedInMinutes: 180), Now, Window);

        Assert.Equal(Timeliness.OnTime, a.Timeliness);
        Assert.Empty(a.Flags);
        Assert.Equal(3, a.Priority);
    }

    [Fact]
    public void Driver_becoming_unavailable_keeps_the_delivery_visible_and_flagged()
    {
        var usman = AvailableDriver(4, "Usman Tariq");
        var delivery = AssignedDelivery(usman, promisedInMinutes: 180);
        usman.SetAvailability(DriverAvailability.Unavailable, Now);

        var a = DeliveryAssessor.Assess(delivery, Now, Window);

        Assert.Equal(DeliveryStatus.Assigned, delivery.Status); // not silently dropped back or removed
        Assert.Equal(Timeliness.AtRisk, a.Timeliness);
        Assert.True(a.DriverUnavailable);
        Assert.Equal(1, a.Priority);
        Assert.Contains(a.Flags, f => f.Code == "NEEDS_REASSIGNMENT");
    }

    [Fact]
    public void In_transit_with_unavailable_driver_asks_for_supervisor_handover()
    {
        var sana = AvailableDriver(3, "Sana Iqbal");
        var delivery = InTransitDelivery(sana, promisedInMinutes: 180);
        sana.SetAvailability(DriverAvailability.Unavailable, Now);

        var a = DeliveryAssessor.Assess(delivery, Now, Window);

        Assert.Contains(a.Flags, f => f.Code == "NEEDS_HANDOVER");
    }
}

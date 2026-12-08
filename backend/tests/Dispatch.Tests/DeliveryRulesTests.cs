using Dispatch.Api.Domain;
using static Dispatch.Tests.TestData;

namespace Dispatch.Tests;

/// <summary>Business rules from the brief and stakeholder notes, tested without database or HTTP.</summary>
public class DeliveryRulesTests
{
    // ---------------------------------------------------------------- "A delivery should not be assigned to a driver who is unavailable"

    [Fact]
    public void Assigning_a_pending_delivery_to_an_available_driver_sets_status_and_records_history()
    {
        var delivery = PendingDelivery();
        var ali = AvailableDriver(1);

        var result = delivery.AssignDriver(ali, null, Dispatcher, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(DeliveryStatus.Assigned, delivery.Status);
        Assert.Equal(1, delivery.AssignedDriverId);
        var last = delivery.History.Last();
        Assert.Equal(HistoryEventType.Assigned, last.EventType);
        Assert.Equal("Ali Hassan", last.ToDriverName);
        Assert.Equal("Sara Khan", last.PerformedByName);
    }

    [Fact]
    public void Cannot_assign_an_unavailable_driver()
    {
        var delivery = PendingDelivery();

        var result = delivery.AssignDriver(UnavailableDriver(4), null, Dispatcher, Now);

        Assert.Equal("DRIVER_UNAVAILABLE", result.Error!.Code);
        Assert.Equal(DeliveryStatus.Pending, delivery.Status);
        Assert.Null(delivery.AssignedDriverId);
    }

    // ---------------------------------------------------------------- "Reassign if the first driver calls in sick. Keep the history."

    [Fact]
    public void Reassigning_requires_a_reason()
    {
        var delivery = AssignedDelivery(AvailableDriver(1));

        var result = delivery.AssignDriver(AvailableDriver(2, "Bilal Ahmed"), "  ", Dispatcher, Now);

        Assert.Equal("REASON_REQUIRED", result.Error!.Code);
        Assert.Equal(1, delivery.AssignedDriverId);
    }

    [Fact]
    public void Reassigning_keeps_the_previous_driver_in_history()
    {
        var usman = AvailableDriver(4, "Usman Tariq");
        var delivery = AssignedDelivery(usman);
        usman.SetAvailability(DriverAvailability.Unavailable, Now); // called in sick

        var result = delivery.AssignDriver(AvailableDriver(2, "Bilal Ahmed"), "Usman called in sick", Dispatcher, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(DeliveryStatus.Assigned, delivery.Status);
        Assert.Equal(2, delivery.AssignedDriverId);
        var last = delivery.History.Last();
        Assert.Equal(HistoryEventType.Reassigned, last.EventType);
        Assert.Equal("Usman Tariq", last.FromDriverName);
        Assert.Equal("Bilal Ahmed", last.ToDriverName);
        Assert.Equal("Usman called in sick", last.Reason);
    }

    [Fact]
    public void Reassigning_to_the_same_driver_is_rejected()
    {
        var ali = AvailableDriver(1);
        var delivery = AssignedDelivery(ali);

        var result = delivery.AssignDriver(ali, "same again", Dispatcher, Now);

        Assert.Equal("SAME_DRIVER", result.Error!.Code);
    }

    // ---------------------------------------------------------------- "Once In Transit, don't let anyone change its driver"

    [Fact]
    public void Dispatcher_cannot_change_the_driver_of_an_in_transit_delivery()
    {
        var sana = AvailableDriver(3, "Sana Iqbal");
        var delivery = InTransitDelivery(sana);
        sana.SetAvailability(DriverAvailability.Unavailable, Now); // even when the driver is sick

        var result = delivery.AssignDriver(AvailableDriver(1), "Sana is sick", Dispatcher, Now);

        Assert.Equal("DELIVERY_IN_TRANSIT_LOCKED", result.Error!.Code);
        Assert.Equal(3, delivery.AssignedDriverId);
    }

    [Fact]
    public void Supervisor_cannot_hand_over_while_the_current_driver_is_still_available()
    {
        var delivery = InTransitDelivery(AvailableDriver(3, "Sana Iqbal"));

        var result = delivery.AssignDriver(AvailableDriver(1), "Prefer Ali", Supervisor, Now);

        Assert.Equal("HANDOVER_NOT_ALLOWED", result.Error!.Code);
    }

    [Fact]
    public void Supervisor_can_hand_over_an_in_transit_delivery_when_the_driver_is_unavailable()
    {
        var sana = AvailableDriver(3, "Sana Iqbal");
        var delivery = InTransitDelivery(sana);
        sana.SetAvailability(DriverAvailability.Unavailable, Now);

        var result = delivery.AssignDriver(AvailableDriver(1), "Sana's bike broke down", Supervisor, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(DeliveryStatus.InTransit, delivery.Status); // still on its way
        Assert.Equal(1, delivery.AssignedDriverId);
        var last = delivery.History.Last();
        Assert.Equal(HistoryEventType.Handover, last.EventType);
        Assert.Equal("Sana Iqbal", last.FromDriverName);
        Assert.Equal(UserRole.Supervisor, last.PerformedByRole);
    }

    [Fact]
    public void Supervisor_handover_requires_a_reason()
    {
        var sana = AvailableDriver(3, "Sana Iqbal");
        var delivery = InTransitDelivery(sana);
        sana.SetAvailability(DriverAvailability.Unavailable, Now);

        var result = delivery.AssignDriver(AvailableDriver(1), null, Supervisor, Now);

        Assert.Equal("REASON_REQUIRED", result.Error!.Code);
    }

    [Fact]
    public void Delivered_delivery_cannot_get_a_new_driver_even_from_a_supervisor()
    {
        var ali = AvailableDriver(1);
        var delivery = InTransitDelivery(ali);
        delivery.ChangeStatus(DeliveryStatus.Delivered, Dispatcher, Now);

        var result = delivery.AssignDriver(AvailableDriver(2, "Bilal Ahmed"), "late change", Supervisor, Now);

        Assert.Equal("DELIVERY_COMPLETED", result.Error!.Code);
    }

    // ---------------------------------------------------------------- unassign

    [Fact]
    public void Unassigning_returns_the_delivery_to_pending_and_keeps_history()
    {
        var delivery = AssignedDelivery(AvailableDriver(1));

        var result = delivery.Unassign("Customer asked to hold", Dispatcher, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(DeliveryStatus.Pending, delivery.Status);
        Assert.Null(delivery.AssignedDriverId);
        Assert.Equal(HistoryEventType.Unassigned, delivery.History.Last().EventType);
        Assert.Equal("Ali Hassan", delivery.History.Last().FromDriverName);
    }

    [Fact]
    public void In_transit_delivery_cannot_be_unassigned()
    {
        var delivery = InTransitDelivery(AvailableDriver(1));

        Assert.Equal("NOTHING_TO_UNASSIGN", delivery.Unassign("stop", Supervisor, Now).Error!.Code);
    }

    // ---------------------------------------------------------------- status state machine

    [Theory]
    [InlineData(DeliveryStatus.InTransit)]
    [InlineData(DeliveryStatus.Delivered)]
    public void Pending_delivery_cannot_skip_ahead(DeliveryStatus target)
    {
        var delivery = PendingDelivery();

        Assert.Equal("INVALID_STATUS_TRANSITION", delivery.ChangeStatus(target, Dispatcher, Now).Error!.Code);
    }

    [Fact]
    public void Old_or_delayed_update_cannot_move_a_delivered_delivery_backwards()
    {
        var delivery = InTransitDelivery(AvailableDriver(1));
        Assert.True(delivery.ChangeStatus(DeliveryStatus.Delivered, Dispatcher, Now).IsSuccess);

        var late = delivery.ChangeStatus(DeliveryStatus.InTransit, Dispatcher, Now.AddMinutes(1));

        Assert.Equal("INVALID_STATUS_TRANSITION", late.Error!.Code);
        Assert.Equal(DeliveryStatus.Delivered, delivery.Status);
    }

    [Fact]
    public void Trip_cannot_start_when_the_assigned_driver_is_unavailable()
    {
        var usman = AvailableDriver(4, "Usman Tariq");
        var delivery = AssignedDelivery(usman);
        usman.SetAvailability(DriverAvailability.Unavailable, Now);

        Assert.Equal("DRIVER_UNAVAILABLE", delivery.ChangeStatus(DeliveryStatus.InTransit, Dispatcher, Now).Error!.Code);
    }

    [Fact]
    public void Marking_delivered_sets_delivered_time()
    {
        var delivery = InTransitDelivery(AvailableDriver(1));

        delivery.ChangeStatus(DeliveryStatus.Delivered, Dispatcher, Now.AddMinutes(30));

        Assert.Equal(Now.AddMinutes(30), delivery.DeliveredAt);
    }

    [Fact]
    public void Every_change_increments_the_version()
    {
        var delivery = PendingDelivery();
        Assert.Equal(0, delivery.Version);

        delivery.AssignDriver(AvailableDriver(1), null, Dispatcher, Now);
        delivery.ChangeStatus(DeliveryStatus.InTransit, Dispatcher, Now);

        Assert.Equal(2, delivery.Version);
    }

    // ---------------------------------------------------------------- create validation

    [Fact]
    public void Create_rejects_a_promised_time_in_the_past()
    {
        var result = Delivery.Create("House 1, Street 2, Lahore", Now.AddMinutes(-1), Dispatcher, Now);

        Assert.Equal("PROMISED_TIME_IN_PAST", result.Error!.Code);
    }

    [Fact]
    public void Create_rejects_a_too_short_destination()
    {
        var result = Delivery.Create("abc", Now.AddHours(1), Dispatcher, Now);

        Assert.Equal("DESTINATION_INVALID", result.Error!.Code);
    }
}

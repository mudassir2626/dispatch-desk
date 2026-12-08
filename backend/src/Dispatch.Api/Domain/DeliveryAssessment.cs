namespace Dispatch.Api.Domain;

public sealed record DeliveryFlag(string Code, string Label, string Severity);

/// <summary>Result of looking at a delivery "right now". Never stored, always computed from data + clock.</summary>
public sealed record Assessment(
    Timeliness Timeliness,
    int MinutesToPromise,
    bool DriverUnavailable,
    IReadOnlyList<DeliveryFlag> Flags,
    int Priority);

public static class DeliveryAssessor
{
    /// <summary>
    /// Late    = not delivered and the promised time has passed (Product owner's definition).
    /// At risk = not late yet, but due within <paramref name="atRiskWindow"/> OR its driver became unavailable.
    /// Priority (lower = higher on the board): 0 late, 1 driver unavailable, 2 at risk, 3 normal, 9 delivered.
    /// </summary>
    public static Assessment Assess(Delivery d, DateTime now, TimeSpan atRiskWindow)
    {
        var minutes = (int)Math.Floor((d.PromisedAt - now).TotalMinutes);

        if (d.Status == DeliveryStatus.Delivered)
        {
            var deliveredLate = d.DeliveredAt > d.PromisedAt;
            var flags = deliveredLate
                ? new[] { new DeliveryFlag("DELIVERED_LATE", "Delivered after promised time", "info") }
                : Array.Empty<DeliveryFlag>();
            return new Assessment(deliveredLate ? Timeliness.DeliveredLate : Timeliness.DeliveredOnTime,
                minutes, false, flags, 9);
        }

        var late = now > d.PromisedAt;
        var dueSoon = !late && d.PromisedAt - now <= atRiskWindow;
        var driverUnavailable = d.AssignedDriver is { IsAvailable: false };

        var result = new List<DeliveryFlag>();
        if (late)
            result.Add(new("LATE", $"Late by {FormatMinutes(-minutes)}", "danger"));
        else if (dueSoon)
            result.Add(new("DUE_SOON", $"Due in {FormatMinutes(minutes)}", "warning"));

        if (driverUnavailable && d.Status == DeliveryStatus.Assigned)
            result.Add(new("NEEDS_REASSIGNMENT", $"{d.AssignedDriver!.Name} unavailable - reassign", "danger"));
        if (driverUnavailable && d.Status == DeliveryStatus.InTransit)
            result.Add(new("NEEDS_HANDOVER", $"{d.AssignedDriver!.Name} unavailable - supervisor handover needed", "danger"));
        if (d.Status == DeliveryStatus.Pending && (late || dueSoon))
            result.Add(new("NO_DRIVER", "No driver assigned yet", "warning"));

        var timeliness = late ? Timeliness.Late
            : dueSoon || driverUnavailable ? Timeliness.AtRisk
            : Timeliness.OnTime;

        var priority = late ? 0
            : driverUnavailable ? 1
            : timeliness == Timeliness.AtRisk ? 2
            : 3;

        return new Assessment(timeliness, minutes, driverUnavailable, result, priority);
    }

    private static string FormatMinutes(int minutes)
    {
        if (minutes < 1) return "less than a minute";
        if (minutes < 60) return $"{minutes} min";
        var h = minutes / 60;
        var m = minutes % 60;
        return m == 0 ? $"{h} h" : $"{h} h {m} min";
    }
}

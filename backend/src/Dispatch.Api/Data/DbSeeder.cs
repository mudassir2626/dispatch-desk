using Dispatch.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dispatch.Api.Data;

/// <summary>
/// Seeds a small, realistic data set. Times are relative to "now" so every scenario
/// (late, at risk, driver unavailable, in transit, delivered late) is visible on first run.
/// Data is created through the domain methods, so seeded history looks exactly like real history.
/// </summary>
public class DbSeeder(DispatchDbContext db, TimeProvider time, ILogger<DbSeeder> logger)
{
    public async Task SeedIfEmptyAsync(CancellationToken ct = default)
    {
        if (!await db.Users.AnyAsync(ct))
        {
            db.Users.AddRange(
                new AppUser("Sara Khan", UserRole.Dispatcher),
                new AppUser("Hamza Ali", UserRole.Dispatcher),
                new AppUser("Ahmed Raza", UserRole.Supervisor),
                new AppUser("Ayesha Noor", UserRole.Support));
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Seeded users");
        }

        if (!await db.Drivers.AnyAsync(ct))
        {
            await SeedOperationalDataAsync(ct);
        }
    }

    /// <summary>Deletes deliveries, history and drivers, then seeds them again (used by the Supervisor "Reset demo data" button).</summary>
    public async Task ResetOperationalDataAsync(CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.DeliveryHistory.ExecuteDeleteAsync(ct);
        await db.Deliveries.ExecuteDeleteAsync(ct);
        await db.Drivers.ExecuteDeleteAsync(ct);
        db.ChangeTracker.Clear();
        await SeedOperationalDataAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task SeedOperationalDataAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var t = (int minutes) => now.AddMinutes(minutes);

        var dispatcherUser = await db.Users.FirstAsync(u => u.Role == UserRole.Dispatcher, ct);
        var supervisorUser = await db.Users.FirstAsync(u => u.Role == UserRole.Supervisor, ct);
        var sara = new Actor(dispatcherUser.Id, dispatcherUser.Name, dispatcherUser.Role);
        var ahmed = new Actor(supervisorUser.Id, supervisorUser.Name, supervisorUser.Role);

        var ali = new Driver("Ali Hassan", "+92 300 1111111", DriverAvailability.Available, t(-300));
        var bilal = new Driver("Bilal Ahmed", "+92 300 2222222", DriverAvailability.Available, t(-300));
        var sana = new Driver("Sana Iqbal", "+92 300 3333333", DriverAvailability.Available, t(-300));
        var usman = new Driver("Usman Tariq", "+92 300 4444444", DriverAvailability.Available, t(-300));
        var zainab = new Driver("Zainab Malik", "+92 300 5555555", DriverAvailability.Available, t(-300));
        var fahad = new Driver("Fahad Sheikh", "+92 300 6666666", DriverAvailability.Unavailable, t(-300));
        db.Drivers.AddRange(ali, bilal, sana, usman, zainab, fahad);
        await db.SaveChangesAsync(ct); // driver ids are needed by the history rows

        var deliveries = new List<Delivery>();
        Delivery New(string destination, int promisedInMinutes, int createdMinutesAgo)
        {
            var d = Delivery.CreateUnchecked(destination, t(promisedInMinutes), sara, t(-createdMinutesAgo));
            deliveries.Add(d);
            return d;
        }

        // 1. Pending and already late (no driver) -> top of the board
        New("House 14, Street 7, F-8/3, Islamabad", -20, 180);

        // 2. Assigned and late
        var d2 = New("Plot 22, Block 5, Clifton, Karachi", -5, 200);
        d2.AssignDriver(bilal, null, sara, t(-150));

        // 3. Pending, due soon (at risk)
        New("Office 301, Arfa Tower, Lahore", 20, 60);

        // 4. Assigned, on time
        var d4 = New("12-B Gulberg III, Lahore", 90, 90);
        d4.AssignDriver(ali, null, sara, t(-60));

        // 5. Assigned to a driver who later called in sick -> "Needs reassignment" (dispatch supervisor's note)
        var d5 = New("Shop 9, Saddar Bazaar, Rawalpindi", 60, 120);
        d5.AssignDriver(usman, null, sara, t(-90));

        // 6. In transit, on time
        var d6 = New("Flat 5, Bahria Heights, Karachi", 45, 150);
        d6.AssignDriver(sana, null, sara, t(-120));
        d6.ChangeStatus(DeliveryStatus.InTransit, sara, t(-30));

        // 7. In transit, due soon
        var d7 = New("Street 3, DHA Phase 6, Karachi", 25, 160);
        d7.AssignDriver(zainab, null, sara, t(-130));
        d7.ChangeStatus(DeliveryStatus.InTransit, sara, t(-40));

        // 8. Delivered on time, with a reassignment in its history (operations manager's note)
        var d8 = New("House 7, Model Town, Lahore", -60, 300);
        d8.AssignDriver(bilal, null, sara, t(-240));
        d8.AssignDriver(ali, "Bilal's van broke down", sara, t(-200));
        d8.ChangeStatus(DeliveryStatus.InTransit, sara, t(-150));
        d8.ChangeStatus(DeliveryStatus.Delivered, sara, t(-75));

        // 9. Delivered late
        var d9 = New("Block C, Johar Town, Lahore", -120, 320);
        d9.AssignDriver(bilal, null, sara, t(-260));
        d9.ChangeStatus(DeliveryStatus.InTransit, sara, t(-180));
        d9.ChangeStatus(DeliveryStatus.Delivered, sara, t(-100));

        // 10. Pending, plenty of time
        New("Main Boulevard, Gulshan-e-Iqbal, Karachi", 180, 20);

        db.Deliveries.AddRange(deliveries);

        // Usman calls in sick AFTER being assigned delivery 5.
        usman.SetAvailability(DriverAvailability.Unavailable, t(-15));

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Drivers} drivers and {Deliveries} deliveries (supervisor: {Supervisor})",
            6, deliveries.Count, ahmed.Name);
    }
}

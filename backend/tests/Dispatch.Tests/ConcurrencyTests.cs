using Dispatch.Api.Application;
using Dispatch.Api.Data;
using Dispatch.Api.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Dispatch.Tests;

/// <summary>
/// "What happens if two operators try to assign the same driver or delivery at nearly the same time?"
/// Uses a real relational database (SQLite in-memory) so EF Core's concurrency tokens are exercised.
/// </summary>
public sealed class ConcurrencyTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly Actor _sara;
    private readonly Actor _hamza;

    public ConcurrencyTests()
    {
        _connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
        new DbSeeder(db, TimeProvider.System, NullLogger<DbSeeder>.Instance).SeedIfEmptyAsync().GetAwaiter().GetResult();

        var users = db.Users.Where(u => u.Role == UserRole.Dispatcher).OrderBy(u => u.Id).ToList();
        _sara = new Actor(users[0].Id, users[0].Name, users[0].Role);
        _hamza = new Actor(users[1].Id, users[1].Name, users[1].Role);
    }

    public void Dispose() => _connection.Dispose();

    private DispatchDbContext NewContext() =>
        new(new DbContextOptionsBuilder<DispatchDbContext>().UseSqlite(_connection).Options);

    private DispatchService NewService(DispatchDbContext db) =>
        new(db, TimeProvider.System, Options.Create(new DispatchOptions()));

    private (int DeliveryId, int Version, int DriverA, int DriverB) PendingDeliveryAndTwoAvailableDrivers()
    {
        using var db = NewContext();
        var delivery = db.Deliveries.First(d => d.Status == DeliveryStatus.Pending);
        var drivers = db.Drivers.Where(d => d.Availability == DriverAvailability.Available).OrderBy(d => d.Id).Take(2).ToList();
        return (delivery.Id, delivery.Version, drivers[0].Id, drivers[1].Id);
    }

    [Fact]
    public async Task Second_operator_with_the_same_version_gets_a_conflict()
    {
        var (deliveryId, version, driverA, driverB) = PendingDeliveryAndTwoAvailableDrivers();

        // Both operators saw the same board (same version) and press "Assign".
        await using var db1 = NewContext();
        var first = await NewService(db1).AssignDriverAsync(deliveryId,
            new AssignDriverRequest { DriverId = driverA, ExpectedVersion = version }, _sara, default);

        await using var db2 = NewContext();
        var second = await NewService(db2).AssignDriverAsync(deliveryId,
            new AssignDriverRequest { DriverId = driverB, ExpectedVersion = version }, _hamza, default);

        Assert.True(first.IsSuccess);
        Assert.Equal("CONCURRENCY_CONFLICT", second.Error!.Code);

        await using var check = NewContext();
        var saved = await check.Deliveries.SingleAsync(d => d.Id == deliveryId);
        Assert.Equal(driverA, saved.AssignedDriverId); // first write wins, nothing silently overwritten
    }

    [Fact]
    public async Task Database_rejects_a_write_that_raced_after_loading()
    {
        var (deliveryId, _, driverA, driverB) = PendingDeliveryAndTwoAvailableDrivers();
        var now = DateTime.UtcNow;

        // Operator 1 loads the delivery and changes it in memory...
        await using var db1 = NewContext();
        var delivery1 = await db1.Deliveries.Include(d => d.AssignedDriver).SingleAsync(d => d.Id == deliveryId);
        var driver1 = await db1.Drivers.SingleAsync(d => d.Id == driverA);
        Assert.True(delivery1.AssignDriver(driver1, null, _sara, now).IsSuccess);

        // ...meanwhile operator 2 loads, changes and saves first.
        await using var db2 = NewContext();
        var delivery2 = await db2.Deliveries.Include(d => d.AssignedDriver).SingleAsync(d => d.Id == deliveryId);
        var driver2 = await db2.Drivers.SingleAsync(d => d.Id == driverB);
        Assert.True(delivery2.AssignDriver(driver2, null, _hamza, now).IsSuccess);
        await db2.SaveChangesAsync();

        // Operator 1's UPDATE ... WHERE Version = @old affects 0 rows.
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db1.SaveChangesAsync());
    }

    [Fact]
    public async Task Assignment_that_races_with_the_driver_becoming_unavailable_is_rejected()
    {
        var (deliveryId, _, driverA, _) = PendingDeliveryAndTwoAvailableDrivers();
        var now = DateTime.UtcNow;

        // Operator loads delivery + driver (still available)...
        await using var db1 = NewContext();
        var delivery = await db1.Deliveries.Include(d => d.AssignedDriver).SingleAsync(d => d.Id == deliveryId);
        var driver = await db1.Drivers.SingleAsync(d => d.Id == driverA);
        Assert.True(delivery.AssignDriver(driver, null, _sara, now).IsSuccess);

        // ...supervisor marks the driver unavailable and saves first.
        await using var db2 = NewContext();
        var sameDriver = await db2.Drivers.SingleAsync(d => d.Id == driverA);
        Assert.True(sameDriver.SetAvailability(DriverAvailability.Unavailable, now).IsSuccess);
        await db2.SaveChangesAsync();

        // The assignment bumps the driver's version too, so it cannot slip through.
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db1.SaveChangesAsync());
    }

    [Fact]
    public async Task Stale_expected_version_is_rejected_before_any_change()
    {
        var (deliveryId, version, driverA, _) = PendingDeliveryAndTwoAvailableDrivers();

        await using var db = NewContext();
        var result = await NewService(db).AssignDriverAsync(deliveryId,
            new AssignDriverRequest { DriverId = driverA, ExpectedVersion = version + 5 }, _sara, default);

        Assert.Equal("CONCURRENCY_CONFLICT", result.Error!.Code);
    }

    [Fact]
    public async Task Seeded_history_is_persisted_and_readable()
    {
        await using var db = NewContext();
        var reassigned = await db.DeliveryHistory.FirstAsync(h => h.EventType == HistoryEventType.Reassigned);

        var history = await NewService(db).GetHistoryAsync(reassigned.DeliveryId, default);

        Assert.True(history.IsSuccess);
        Assert.Contains(history.Value!, h => h.EventType == HistoryEventType.Reassigned && h.FromDriverName != null);
        Assert.All(history.Value!, h => Assert.Equal(DateTimeKind.Utc, h.OccurredAt.Kind));
    }
}

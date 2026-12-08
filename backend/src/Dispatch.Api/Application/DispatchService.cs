using Dispatch.Api.Data;
using Dispatch.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dispatch.Api.Application;

/// <summary>
/// Application service: loads aggregates, calls the domain, saves with optimistic concurrency, maps to DTOs.
/// It contains no business rules of its own (those live in Delivery / Driver / DeliveryAssessor).
/// </summary>
public class DispatchService(DispatchDbContext db, TimeProvider time, IOptions<DispatchOptions> options)
{
    private readonly TimeSpan _atRiskWindow = TimeSpan.FromMinutes(options.Value.AtRiskWindowMinutes);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ------------------------------------------------------------------ queries

    /// <param name="view">active (default) | delivered | all</param>
    public async Task<BoardDto> GetBoardAsync(string? view, Actor actor, CancellationToken ct)
    {
        var now = Now;

        // Prototype: load everything and assess in memory (tens of rows). See DECISIONS.md for the "thousands" plan.
        var deliveries = await db.Deliveries
            .AsNoTracking()
            .Include(d => d.AssignedDriver)
            .ToListAsync(ct);

        var assessed = deliveries.Select(d => (Delivery: d, Assessment: DeliveryAssessor.Assess(d, now, _atRiskWindow))).ToList();

        var active = assessed.Where(x => x.Delivery.Status != DeliveryStatus.Delivered).ToList();
        var summary = new BoardSummaryDto(
            Late: active.Count(x => x.Assessment.Timeliness == Timeliness.Late),
            AtRisk: active.Count(x => x.Assessment.Timeliness == Timeliness.AtRisk),
            NeedsAttention: active.Count(x => x.Assessment.DriverUnavailable),
            Pending: active.Count(x => x.Delivery.Status == DeliveryStatus.Pending),
            Assigned: active.Count(x => x.Delivery.Status == DeliveryStatus.Assigned),
            InTransit: active.Count(x => x.Delivery.Status == DeliveryStatus.InTransit),
            DeliveredLast24h: assessed.Count(x => x.Delivery.DeliveredAt >= now.AddHours(-24)));

        IEnumerable<(Delivery Delivery, Assessment Assessment)> rows = (view ?? "active").ToLowerInvariant() switch
        {
            "delivered" => assessed.Where(x => x.Delivery.Status == DeliveryStatus.Delivered)
                                   .OrderByDescending(x => x.Delivery.DeliveredAt),
            "all" => assessed.OrderBy(x => x.Assessment.Priority).ThenBy(x => x.Delivery.PromisedAt),
            _ => active.OrderBy(x => x.Assessment.Priority).ThenBy(x => x.Delivery.PromisedAt)
        };

        return new BoardDto(now, summary, rows.Select(x => ToDto(x.Delivery, x.Assessment, actor)).ToList());
    }

    public async Task<Result<DeliveryDto>> GetDeliveryAsync(int id, Actor actor, CancellationToken ct)
    {
        var delivery = await db.Deliveries.AsNoTracking().Include(d => d.AssignedDriver)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
        return delivery is null ? Errors.DeliveryNotFound(id) : ToDto(delivery, actor);
    }

    public async Task<Result<IReadOnlyList<HistoryEntryDto>>> GetHistoryAsync(int id, CancellationToken ct)
    {
        if (!await db.Deliveries.AnyAsync(d => d.Id == id, ct))
            return Errors.DeliveryNotFound(id);

        var entries = await db.DeliveryHistory.AsNoTracking()
            .Where(h => h.DeliveryId == id)
            .OrderBy(h => h.OccurredAt).ThenBy(h => h.Id)
            .ToListAsync(ct);

        IReadOnlyList<HistoryEntryDto> dtos = entries.Select(h => new HistoryEntryDto(
            h.Id, h.EventType, h.Describe(), h.FromStatus, h.ToStatus, h.FromDriverName, h.ToDriverName,
            h.Reason, h.PerformedByName, h.PerformedByRole, h.OccurredAt)).ToList();
        return Result<IReadOnlyList<HistoryEntryDto>>.Ok(dtos);
    }

    public async Task<IReadOnlyList<DriverDto>> GetDriversAsync(CancellationToken ct)
    {
        var drivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Name).ToListAsync(ct);
        var activeCounts = await db.Deliveries.AsNoTracking()
            .Where(d => d.AssignedDriverId != null && d.Status != DeliveryStatus.Delivered)
            .GroupBy(d => d.AssignedDriverId!.Value)
            .Select(g => new { DriverId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DriverId, x => x.Count, ct);

        return drivers.Select(d => ToDto(d, activeCounts.GetValueOrDefault(d.Id))).ToList();
    }

    // ------------------------------------------------------------------ commands

    public async Task<Result<DeliveryDto>> CreateDeliveryAsync(CreateDeliveryRequest request, Actor actor, CancellationToken ct)
    {
        var created = Delivery.Create(request.Destination, request.PromisedAt!.Value.UtcDateTime, actor, Now);
        if (!created.IsSuccess) return created.Error!;

        db.Deliveries.Add(created.Value!);
        await db.SaveChangesAsync(ct);
        return ToDto(created.Value!, actor);
    }

    public async Task<Result<DeliveryDto>> AssignDriverAsync(int deliveryId, AssignDriverRequest request, Actor actor, CancellationToken ct)
    {
        var delivery = await LoadForUpdateAsync(deliveryId, ct);
        if (delivery is null) return Errors.DeliveryNotFound(deliveryId);
        if (delivery.Version != request.ExpectedVersion) return Errors.ConcurrencyConflict;

        var driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == request.DriverId, ct);
        if (driver is null) return Errors.DriverNotFound(request.DriverId!.Value);

        var result = delivery.AssignDriver(driver, request.Reason, actor, Now);
        if (!result.IsSuccess) return result.Error!;

        return await SaveAndMapAsync(delivery, actor, ct);
    }

    public async Task<Result<DeliveryDto>> UnassignAsync(int deliveryId, UnassignRequest request, Actor actor, CancellationToken ct)
    {
        var delivery = await LoadForUpdateAsync(deliveryId, ct);
        if (delivery is null) return Errors.DeliveryNotFound(deliveryId);
        if (delivery.Version != request.ExpectedVersion) return Errors.ConcurrencyConflict;

        var result = delivery.Unassign(request.Reason, actor, Now);
        if (!result.IsSuccess) return result.Error!;

        return await SaveAndMapAsync(delivery, actor, ct);
    }

    public async Task<Result<DeliveryDto>> ChangeStatusAsync(int deliveryId, ChangeStatusRequest request, Actor actor, CancellationToken ct)
    {
        var delivery = await LoadForUpdateAsync(deliveryId, ct);
        if (delivery is null) return Errors.DeliveryNotFound(deliveryId);
        if (delivery.Version != request.ExpectedVersion) return Errors.ConcurrencyConflict;

        var result = delivery.ChangeStatus(request.Status!.Value, actor, Now);
        if (!result.IsSuccess) return result.Error!;

        return await SaveAndMapAsync(delivery, actor, ct);
    }

    public async Task<Result<DriverDto>> SetDriverAvailabilityAsync(int driverId, SetAvailabilityRequest request, CancellationToken ct)
    {
        var driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == driverId, ct);
        if (driver is null) return Errors.DriverNotFound(driverId);
        if (driver.Version != request.ExpectedVersion) return Errors.ConcurrencyConflict;

        var result = driver.SetAvailability(request.Availability!.Value, Now);
        if (!result.IsSuccess) return result.Error!;

        var saved = await TrySaveAsync(ct);
        if (!saved.IsSuccess) return saved.Error!;

        var active = await db.Deliveries.CountAsync(
            d => d.AssignedDriverId == driverId && d.Status != DeliveryStatus.Delivered, ct);
        return ToDto(driver, active);
    }

    // ------------------------------------------------------------------ helpers

    private Task<Delivery?> LoadForUpdateAsync(int id, CancellationToken ct) =>
        db.Deliveries.Include(d => d.AssignedDriver).FirstOrDefaultAsync(d => d.Id == id, ct);

    private async Task<Result<DeliveryDto>> SaveAndMapAsync(Delivery delivery, Actor actor, CancellationToken ct)
    {
        var saved = await TrySaveAsync(ct);
        if (!saved.IsSuccess) return saved.Error!;
        return ToDto(delivery, actor);
    }

    /// <summary>
    /// EF Core issues "UPDATE ... WHERE Id = @id AND Version = @originalVersion".
    /// If another request saved first, 0 rows are affected and EF throws -> we return 409.
    /// </summary>
    private async Task<Result> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return Errors.ConcurrencyConflict;
        }
    }

    private DeliveryDto ToDto(Delivery d, Actor actor) => ToDto(d, DeliveryAssessor.Assess(d, Now, _atRiskWindow), actor);

    internal static DeliveryDto ToDto(Delivery d, Assessment a, Actor actor)
    {
        var driverAvailable = d.AssignedDriver is { IsAvailable: true };

        string? blockedReason = d.Status switch
        {
            DeliveryStatus.Delivered => "Delivered - no further changes.",
            DeliveryStatus.InTransit when !actor.IsSupervisor =>
                "In Transit - driver is locked. A supervisor can hand over only if the driver becomes unavailable.",
            DeliveryStatus.InTransit when driverAvailable =>
                "In Transit - handover is only allowed when the current driver is unavailable.",
            _ when !actor.CanDispatch => "Read-only role.",
            _ => null
        };

        var actions = new DeliveryActionsDto(
            CanAssign: actor.CanDispatch && d.Status == DeliveryStatus.Pending,
            CanReassign: actor.CanDispatch && d.Status == DeliveryStatus.Assigned,
            CanHandover: actor.IsSupervisor && d.Status == DeliveryStatus.InTransit && a.DriverUnavailable,
            CanUnassign: actor.CanDispatch && d.Status == DeliveryStatus.Assigned,
            CanStartTrip: actor.CanDispatch && d.Status == DeliveryStatus.Assigned && driverAvailable,
            CanMarkDelivered: actor.CanDispatch && d.Status == DeliveryStatus.InTransit,
            DriverChangeBlockedReason: blockedReason);

        return new DeliveryDto(
            d.Id,
            d.Reference,
            d.Destination,
            d.PromisedAt,
            d.Status,
            Delivery.FormatStatus(d.Status),
            d.AssignedDriver is null ? null : new DriverSummaryDto(d.AssignedDriver.Id, d.AssignedDriver.Name, d.AssignedDriver.Availability),
            d.CreatedAt,
            d.UpdatedAt,
            d.DeliveredAt,
            d.Version,
            a.Timeliness,
            a.MinutesToPromise,
            a.Flags.Select(f => new FlagDto(f.Code, f.Label, f.Severity)).ToList(),
            a.Priority,
            actions);
    }

    private static DriverDto ToDto(Driver d, int activeDeliveries) =>
        new(d.Id, d.Name, d.Phone, d.Availability, d.AvailabilityChangedAt, activeDeliveries, d.Version);
}

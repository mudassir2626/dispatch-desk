using Dispatch.Api.Application;
using Dispatch.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dispatch.Api.Controllers;

[Route("api/deliveries")]
[Authorize] // every role can read
public class DeliveriesController(DispatchService service) : ApiControllerBase
{
    /// <summary>Dispatch board. view = active (default) | delivered | all. Sorted late first.</summary>
    [HttpGet]
    public async Task<ActionResult<BoardDto>> GetBoard([FromQuery] string? view, CancellationToken ct) =>
        await service.GetBoardAsync(view, CurrentActor, ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<DeliveryDto>> Get(int id, CancellationToken ct) =>
        FromResult(await service.GetDeliveryAsync(id, CurrentActor, ct));

    [HttpGet("{id:int}/history")]
    public async Task<ActionResult<IReadOnlyList<HistoryEntryDto>>> GetHistory(int id, CancellationToken ct) =>
        FromResult(await service.GetHistoryAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = Policies.CanDispatch)]
    public async Task<ActionResult<DeliveryDto>> Create(CreateDeliveryRequest request, CancellationToken ct)
    {
        var result = await service.CreateDeliveryAsync(request, CurrentActor, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value!.Id }, result.Value)
            : Problem(result.Error!);
    }

    /// <summary>Assign (Pending), reassign (Assigned, reason required) or supervisor handover (In Transit + driver unavailable).</summary>
    [HttpPost("{id:int}/assign")]
    [Authorize(Policy = Policies.CanDispatch)]
    public async Task<ActionResult<DeliveryDto>> Assign(int id, AssignDriverRequest request, CancellationToken ct) =>
        FromResult(await service.AssignDriverAsync(id, request, CurrentActor, ct));

    [HttpPost("{id:int}/unassign")]
    [Authorize(Policy = Policies.CanDispatch)]
    public async Task<ActionResult<DeliveryDto>> Unassign(int id, UnassignRequest request, CancellationToken ct) =>
        FromResult(await service.UnassignAsync(id, request, CurrentActor, ct));

    /// <summary>Move status forward: Assigned → InTransit → Delivered.</summary>
    [HttpPost("{id:int}/status")]
    [Authorize(Policy = Policies.CanDispatch)]
    public async Task<ActionResult<DeliveryDto>> ChangeStatus(int id, ChangeStatusRequest request, CancellationToken ct) =>
        FromResult(await service.ChangeStatusAsync(id, request, CurrentActor, ct));
}

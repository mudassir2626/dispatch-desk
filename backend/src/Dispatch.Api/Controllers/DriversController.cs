using Dispatch.Api.Application;
using Dispatch.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dispatch.Api.Controllers;

[Route("api/drivers")]
[Authorize]
public class DriversController(DispatchService service) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<DriverDto>>> GetAll(CancellationToken ct) =>
        Ok(await service.GetDriversAsync(ct));

    /// <summary>Supervisor marks a driver available / unavailable (e.g. called in sick). Their deliveries stay on the board, flagged.</summary>
    [HttpPut("{id:int}/availability")]
    [Authorize(Policy = Policies.SupervisorOnly)]
    public async Task<ActionResult<DriverDto>> SetAvailability(int id, SetAvailabilityRequest request, CancellationToken ct) =>
        FromResult(await service.SetDriverAvailabilityAsync(id, request, ct));
}

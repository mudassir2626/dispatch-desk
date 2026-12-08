using Dispatch.Api.Application;
using Dispatch.Api.Data;
using Dispatch.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Dispatch.Api.Controllers;

[Route("api")]
public class UsersController(DispatchDbContext db) : ApiControllerBase
{
    /// <summary>Users shown on the sign-in screen (no passwords in this prototype).</summary>
    [AllowAnonymous]
    [HttpGet("users")]
    public async Task<ActionResult<IReadOnlyList<UserDto>>> GetUsers(CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync(ct);
        return Ok(users.Select(u => new UserDto(u.Id, u.Name, u.Role)).ToList());
    }

    /// <summary>The signed-in user and what their role allows (drives which buttons the UI shows).</summary>
    [HttpGet("me")]
    public ActionResult<MeDto> Me()
    {
        var actor = CurrentActor;
        return new MeDto(actor.UserId, actor.Name, actor.Role, new PermissionsDto(
            CanDispatch: actor.CanDispatch,
            CanManageDrivers: actor.IsSupervisor,
            CanHandover: actor.IsSupervisor,
            CanResetDemo: actor.IsSupervisor));
    }
}

using Dispatch.Api.Auth;
using Dispatch.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dispatch.Api.Controllers;

[Route("api/demo")]
[Authorize(Policy = Policies.SupervisorOnly)]
public class DemoController(DbSeeder seeder) : ApiControllerBase
{
    /// <summary>Re-creates drivers and deliveries with times relative to now, so every scenario can be tested again.</summary>
    [HttpPost("reset")]
    public async Task<IActionResult> Reset(CancellationToken ct)
    {
        await seeder.ResetOperationalDataAsync(ct);
        return NoContent();
    }
}

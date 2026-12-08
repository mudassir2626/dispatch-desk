using System.Security.Claims;
using Dispatch.Api.Domain;

namespace Dispatch.Api.Auth;

/// <summary>
/// Permission matrix
/// | Action                                   | Dispatcher | Supervisor | Support |
/// |------------------------------------------|------------|------------|---------|
/// | View board, drivers, history             |     ✓      |     ✓      |    ✓    |
/// | Create delivery                          |     ✓      |     ✓      |         |
/// | Assign / reassign / unassign             |     ✓      |     ✓      |         |
/// | Update status (start trip, delivered)    |     ✓      |     ✓      |         |
/// | In-transit handover (driver unavailable) |            |     ✓      |         |
/// | Change driver availability               |            |     ✓      |         |
/// | Reset demo data                          |            |     ✓      |         |
/// The in-transit handover rule is a business rule, so it is enforced inside Delivery.AssignDriver.
/// </summary>
public static class Policies
{
    public const string CanDispatch = nameof(CanDispatch);
    public const string SupervisorOnly = nameof(SupervisorOnly);

    public static readonly string[] DispatchRoles = [nameof(UserRole.Dispatcher), nameof(UserRole.Supervisor)];
}

public static class ClaimsPrincipalExtensions
{
    public static Actor ToActor(this ClaimsPrincipal user)
    {
        var id = int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)
                           ?? throw new InvalidOperationException("User is not authenticated."));
        var name = user.FindFirstValue(ClaimTypes.Name) ?? "Unknown";
        var role = Enum.Parse<UserRole>(user.FindFirstValue(ClaimTypes.Role) ?? nameof(UserRole.Support));
        return new Actor(id, name, role);
    }
}

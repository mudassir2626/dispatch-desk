namespace Dispatch.Api.Domain;

/// <summary>The user performing an action (built from the authenticated principal, not tracked by EF).</summary>
public sealed record Actor(int UserId, string Name, UserRole Role)
{
    public bool CanDispatch => Role is UserRole.Dispatcher or UserRole.Supervisor;
    public bool IsSupervisor => Role == UserRole.Supervisor;
}

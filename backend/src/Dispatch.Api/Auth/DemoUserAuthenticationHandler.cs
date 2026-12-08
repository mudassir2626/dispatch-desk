using System.Security.Claims;
using System.Text.Encodings.Web;
using Dispatch.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Dispatch.Api.Auth;

/// <summary>
/// Prototype authentication: the brief says "do not spend time on authentication", so the client sends
/// the chosen user's id in the X-User-Id header. The user is looked up in the database and their ROLE is
/// turned into a real ClaimsPrincipal, so AUTHORIZATION ([Authorize(Policy = ...)]) is the real thing.
/// Replacing this handler with JWT / Entra ID later does not change any controller.
/// </summary>
public sealed class DemoUserAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    DispatchDbContext db)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "DemoUser";
    public const string HeaderName = "X-User-Id";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var values) || string.IsNullOrWhiteSpace(values.ToString()))
            return AuthenticateResult.NoResult();

        if (!int.TryParse(values.ToString(), out var userId))
            return AuthenticateResult.Fail($"{HeaderName} header must be a number.");

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, Context.RequestAborted);
        if (user is null)
            return AuthenticateResult.Fail("Unknown user.");

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(ClaimTypes.Role, user.Role.ToString())
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Not signed in",
                detail: "Select a user on the sign-in screen first.",
                extensions: new Dictionary<string, object?> { ["code"] = "NOT_AUTHENTICATED" })
            .ExecuteAsync(Context);

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        var role = Context.User.FindFirstValue(ClaimTypes.Role) ?? "unknown";
        return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Not allowed for your role",
                detail: $"Your role ({role}) is not allowed to perform this action.",
                extensions: new Dictionary<string, object?> { ["code"] = "FORBIDDEN_FOR_ROLE" })
            .ExecuteAsync(Context);
    }
}

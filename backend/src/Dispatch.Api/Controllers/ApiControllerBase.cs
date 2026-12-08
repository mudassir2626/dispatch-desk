using Dispatch.Api.Auth;
using Dispatch.Api.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Dispatch.Api.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected Actor CurrentActor => User.ToActor();

    /// <summary>Maps a domain error to RFC 7807 ProblemDetails with a machine-readable "code".</summary>
    protected ActionResult Problem(DomainError error)
    {
        var (status, title) = error.Kind switch
        {
            ErrorKind.Validation => (StatusCodes.Status400BadRequest, "Validation failed"),
            ErrorKind.Forbidden => (StatusCodes.Status403Forbidden, "Not allowed"),
            ErrorKind.NotFound => (StatusCodes.Status404NotFound, "Not found"),
            ErrorKind.Conflict => (StatusCodes.Status409Conflict, "Changed by someone else"),
            ErrorKind.BusinessRule => (StatusCodes.Status422UnprocessableEntity, "Not allowed by dispatch rules"),
            _ => (StatusCodes.Status500InternalServerError, "Error")
        };

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = error.Message,
            Type = $"https://dispatch-desk.local/errors/{error.Code.ToLowerInvariant()}"
        };
        problem.Extensions["code"] = error.Code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }

    protected ActionResult<T> FromResult<T>(Result<T> result) =>
        result.IsSuccess ? Ok(result.Value) : Problem(result.Error!);
}

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Verso.Application.Common;
using Verso.Domain.Common;

namespace Verso.Api.Endpoints;

/// <summary>
/// Turns expected exceptions from the domain and use cases into RFC 7807 problem details
/// (docs/SPEC.md 11.1). Field errors use the standard <c>errors</c> dictionary keyed by camelCase field name.
/// Anything else is left to the default handler (500, no details).
/// </summary>
public sealed class ApiExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            DomainRuleException e => new ValidationProblemDetails(new Dictionary<string, string[]> { [e.Field] = [e.Message] }),
            ValidationFailedException e => new ValidationProblemDetails(e.Errors.ToDictionary()),
            NotFoundException e => new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Not found.", Detail = e.Message },
            ConflictException e => new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Conflict.", Detail = e.Message },
            DbUpdateConcurrencyException => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Changed by someone else.",
                Detail = "This item was changed since you opened it. Reload it and try again.",
            },
            // Two requests raced to use the same unique value (e.g. an ISBN); the loser gets a conflict, not a 500.
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Already exists.",
                Detail = "Something with the same unique value was saved at the same time. Reload and try again.",
            },
            // Something now refers to a row being deleted (a user moved into a library as it was deleted).
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } } => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "In use.",
                Detail = "Something still refers to this item, so it cannot be deleted. Reload and try again.",
            },
            _ => null,
        };
        if (problem is null)
        {
            return false;
        }

        problem.Status ??= StatusCodes.Status400BadRequest;
        context.Response.StatusCode = problem.Status.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}

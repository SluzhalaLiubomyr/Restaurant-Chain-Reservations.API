using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.ErrorHandling;

/// <summary>
/// Turns exceptions into ProblemDetails responses:
/// 404 not found, 409 unique / foreign-key / exclusion / concurrency conflict, 422 business rule, 500 otherwise.
/// (400 validation errors are produced by [ApiController] model validation before an action runs.)
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        var problem = Map(exception);

        if (problem.Status >= StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Unhandled exception");
        else
            logger.LogInformation("Request failed with {Status}: {Detail}", problem.Status, problem.Detail);

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    internal static ProblemDetails Map(Exception exception) => exception switch
    {
        NotFoundException e => Problem(StatusCodes.Status404NotFound, "Not found", e.Message),
        BusinessRuleException e => Problem(StatusCodes.Status422UnprocessableEntity, "Business rule violated", e.Message),
        DbUpdateConcurrencyException => Problem(StatusCodes.Status409Conflict, "Concurrency conflict",
            "The resource was changed by another request. Reload it and try again."),
        DbUpdateException { InnerException: PostgresException pg } => MapPostgres(pg),
        BadHttpRequestException e => Problem(e.StatusCode, "Bad request", e.Message),
        _ => Problem(StatusCodes.Status500InternalServerError, "Server error", "An unexpected error occurred."),
    };

    private static ProblemDetails MapPostgres(PostgresException pg) => pg.SqlState switch
    {
        PostgresErrorCodes.UniqueViolation => Problem(StatusCodes.Status409Conflict, "Duplicate value",
            UniqueViolationMessages.GetValueOrDefault(pg.ConstraintName ?? "",
                $"A record with the same unique value already exists ({pg.ConstraintName}).")),
        PostgresErrorCodes.ForeignKeyViolation => Problem(StatusCodes.Status409Conflict, "Referenced data conflict",
            $"The operation conflicts with related data ({pg.ConstraintName}). " +
            "A record that is still referenced cannot be deleted."),
        PostgresErrorCodes.ExclusionViolation => Problem(StatusCodes.Status409Conflict, "Conflicting booking",
            "The table is already booked for an overlapping time slot."),
        _ => Problem(StatusCodes.Status500InternalServerError, "Server error", "An unexpected database error occurred."),
    };

    private static readonly Dictionary<string, string> UniqueViolationMessages = new()
    {
        [ConstraintNames.TablesRestaurantNumber] = "This restaurant already has a table with that number.",
        [ConstraintNames.CustomersPhone] = "A customer with that phone number already exists.",
        [ConstraintNames.OrdersReservationId] = "This reservation already has an order.",
        [ConstraintNames.OrderItemsOrderMenuItem] =
            "This dish was just added to the order by another request. Reload the order and try again.",
    };

    private static ProblemDetails Problem(int status, string title, string detail) =>
        new() { Status = status, Title = title, Detail = detail };
}

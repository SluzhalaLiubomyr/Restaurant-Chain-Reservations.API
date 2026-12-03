using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
using Reservations.Api.Persistence;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Controllers;

/// <summary>Tables of a restaurant.</summary>
[ApiController]
[Route("restaurants/{restaurantId:int}/tables")]
[Produces("application/json")]
public sealed class TablesController(AppDbContext db) : ControllerBase
{
    /// <summary>Lists the restaurant's tables, ordered by number.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TableResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<TableResponse>> List(int restaurantId, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);
        var tables = await db.Tables.AsNoTracking()
            .Where(t => t.RestaurantId == restaurantId)
            .OrderBy(t => t.Number)
            .ToListAsync(ct);
        return tables.Select(TableResponse.From).ToList();
    }

    /// <summary>Gets one table of the restaurant.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="id">Table id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetTable))]
    [ProducesResponseType<TableResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<TableResponse> GetTable(int restaurantId, int id, CancellationToken ct) =>
        TableResponse.From(await Find(restaurantId, id, ct, tracking: false));

    /// <summary>Adds a table to the restaurant.</summary>
    /// <remarks>The number must be unique within the restaurant (409 otherwise); other restaurants may reuse it.</remarks>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="request">Table number and seats.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost]
    [ProducesResponseType<TableResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TableResponse>> Create(int restaurantId, TableRequest request, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var table = Table.Create(restaurantId, request.Number!.Value, request.Seats!.Value);
        db.Tables.Add(table);
        await db.SaveChangesAsync(ct);

        return CreatedAtRoute(nameof(GetTable), new { restaurantId, id = table.Id }, TableResponse.From(table));
    }

    /// <summary>Changes a table's number or seat count.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="id">Table id.</param>
    /// <param name="request">New values.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType<TableResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<TableResponse> Update(int restaurantId, int id, TableRequest request, CancellationToken ct)
    {
        var table = await Find(restaurantId, id, ct);
        table.Update(request.Number!.Value, request.Seats!.Value);
        await db.SaveChangesAsync(ct);
        return TableResponse.From(table);
    }

    /// <summary>Deletes a table that has no reservations.</summary>
    /// <remarks>Returns 409 if any reservation still references the table.</remarks>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="id">Table id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int restaurantId, int id, CancellationToken ct)
    {
        var table = await Find(restaurantId, id, ct);
        db.Tables.Remove(table);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<Table> Find(int restaurantId, int id, CancellationToken ct, bool tracking = true)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);
        var query = tracking ? db.Tables : db.Tables.AsNoTracking();
        return await query.FirstOrDefaultAsync(t => t.Id == id && t.RestaurantId == restaurantId, ct)
               ?? throw new NotFoundException(nameof(Table), id);
    }
}

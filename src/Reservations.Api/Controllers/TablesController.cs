using Microsoft.AspNetCore.Mvc;
using Reservations.Application.Contracts;
using Reservations.Application.Tables;

namespace Reservations.Api.Controllers;

/// <summary>Tables of a restaurant.</summary>
[ApiController]
[Route("restaurants/{restaurantId:int}/tables")]
[Produces("application/json")]
public sealed class TablesController(TableService tables) : ControllerBase
{
    /// <summary>Lists the restaurant's tables, ordered by number.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TableResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<TableResponse>> List(int restaurantId, CancellationToken ct) =>
        tables.ListAsync(restaurantId, ct);

    /// <summary>Gets one table of the restaurant.</summary>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="id">Table id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetTable))]
    [ProducesResponseType<TableResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<TableResponse> GetTable(int restaurantId, int id, CancellationToken ct) =>
        tables.GetAsync(restaurantId, id, ct);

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
        var table = await tables.CreateAsync(restaurantId, request, ct);
        return CreatedAtRoute(nameof(GetTable), new { restaurantId, id = table.Id }, table);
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
    public Task<TableResponse> Update(int restaurantId, int id, TableRequest request, CancellationToken ct) =>
        tables.UpdateAsync(restaurantId, id, request, ct);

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
        await tables.DeleteAsync(restaurantId, id, ct);
        return NoContent();
    }
}

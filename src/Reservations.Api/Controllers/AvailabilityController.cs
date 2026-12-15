using Microsoft.AspNetCore.Mvc;
using Reservations.Application.Availability;
using Reservations.Application.Contracts;

namespace Reservations.Api.Controllers;

/// <summary>Search for free tables. All times are Europe/Kyiv local time.</summary>
[ApiController]
[Route("restaurants/{restaurantId:int}/available-tables")]
[Produces("application/json")]
public sealed class AvailabilityController(AvailabilityService availability) : ControllerBase
{
    /// <summary>Lists the restaurant's tables that can be booked for the slot, ordered by number.</summary>
    /// <remarks>
    /// A table is returned when it has at least <c>guests</c> seats and no Created or Confirmed reservation
    /// that overlaps the slot or comes within 15 minutes of it. The list is empty when the slot does not fit
    /// inside the opening hours (overnight hours included), or when it starts in the past or more than 30 days
    /// ahead. The same rules apply as when booking, so every returned table can be booked for this slot.
    /// When editing a reservation, pass its id as <c>excludeReservationId</c>: its own current slot is then
    /// ignored, as it is when the edit is saved, so it can keep its table or shift slightly within its slot.
    /// </remarks>
    /// <param name="restaurantId">Restaurant id.</param>
    /// <param name="query">Date, time, optional duration (default 120 min) and guest count.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TableResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<TableResponse>> Search(
        int restaurantId, [FromQuery] AvailableTablesQuery query, CancellationToken ct) =>
        availability.SearchAsync(restaurantId, query, ct);
}

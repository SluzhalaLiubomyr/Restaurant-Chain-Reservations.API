using Microsoft.AspNetCore.Mvc;
using Reservations.Application.Contracts;
using Reservations.Application.Reservations;

namespace Reservations.Api.Controllers;

/// <summary>Table reservations. All times are Europe/Kyiv local time.</summary>
[ApiController]
[Route("reservations")]
[Produces("application/json")]
public sealed class ReservationsController(ReservationService reservations) : ControllerBase
{
    /// <summary>Lists reservations page by page, ordered by start time, with the customer's name, the table number
    /// and the order id (null while no order is open).</summary>
    /// <remarks>
    /// Filters are optional and combine: restaurant, day of the start (Europe/Kyiv) and status.
    /// <c>totalCount</c> is the number of reservations matching the filters across all pages.
    /// Returns 404 for an unknown restaurant and 400 for invalid filters or paging (pageSize is at most 100).
    /// </remarks>
    /// <param name="query">Optional restaurant, date and status filters, page and page size.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<PagedResponse<ReservationListItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<PagedResponse<ReservationListItem>> List([FromQuery] ReservationListQuery query, CancellationToken ct) =>
        reservations.ListAsync(query, ct);

    /// <summary>Gets one reservation with its status, the customer's name, the table number and the order id
    /// (null while no order is open).</summary>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetReservation))]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ReservationResponse> GetReservation(int id, CancellationToken ct) => reservations.GetAsync(id, ct);

    /// <summary>Books a table for a customer. The reservation starts in the Created status.</summary>
    /// <remarks>
    /// Returns 422 when a business rule is broken:
    /// the whole visit must fit inside the restaurant's opening hours (overnight hours included),
    /// the guest count must be between 1 and the table's seats,
    /// the start may not be in the past nor more than 30 days ahead,
    /// and the table may not have an active booking that overlaps or comes within 15 minutes of this one.
    /// Returns 409 when a concurrent request booked the same slot first.
    /// </remarks>
    /// <param name="request">Customer, table, start, optional duration (default 120 min) and guest count.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReservationResponse>> Create(CreateReservationRequest request, CancellationToken ct)
    {
        var reservation = await reservations.CreateAsync(request, ct);
        return CreatedAtRoute(nameof(GetReservation), new { id = reservation.Id }, reservation);
    }

    /// <summary>Changes a reservation's table, start, duration or guest count.</summary>
    /// <remarks>
    /// Allowed only while the reservation is Created or Confirmed, has not started and has no order (422 otherwise).
    /// The new table must belong to the same restaurant. All booking rules are checked again, ignoring the
    /// reservation's own current slot, so it can be shifted slightly within it.
    /// Returns 409 when a concurrent request booked the same slot first.
    /// </remarks>
    /// <param name="id">Reservation id.</param>
    /// <param name="request">New table, start, duration and guest count.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ReservationResponse> Update(int id, UpdateReservationRequest request, CancellationToken ct) =>
        reservations.UpdateAsync(id, request, ct);

    /// <summary>Deletes a reservation.</summary>
    /// <remarks>
    /// Returns 409 if an order has been opened for the reservation. To free a table without losing
    /// history, cancel the reservation instead.
    /// </remarks>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await reservations.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Confirms a Created reservation. Allowed only before the start.</summary>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/confirm")]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ReservationResponse> Confirm(int id, CancellationToken ct) => reservations.ConfirmAsync(id, ct);

    /// <summary>Cancels a Created or Confirmed reservation. Allowed only before the start and without an order; frees the table.</summary>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ReservationResponse> Cancel(int id, CancellationToken ct) => reservations.CancelAsync(id, ct);

    /// <summary>Marks a Created or Confirmed reservation as a no-show. Allowed only at or after the start and without an order; frees the table.</summary>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/no-show")]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ReservationResponse> MarkNoShow(int id, CancellationToken ct) => reservations.MarkNoShowAsync(id, ct);

    /// <summary>Marks a Confirmed reservation that has no order as completed (a visit without an order).</summary>
    /// <remarks>A reservation with an order is completed by closing the order; here it returns 422.</remarks>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/complete")]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ReservationResponse> Complete(int id, CancellationToken ct) => reservations.CompleteAsync(id, ct);
}

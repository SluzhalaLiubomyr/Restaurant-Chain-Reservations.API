using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
using Reservations.Domain.Common;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Controllers;

/// <summary>Table reservations. All times are Europe/Kyiv local time.</summary>
[ApiController]
[Route("reservations")]
[Produces("application/json")]
public sealed class ReservationsController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    /// <summary>Gets one reservation with its status.</summary>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetReservation))]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ReservationResponse> GetReservation(int id, CancellationToken ct)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct)
                          ?? throw new NotFoundException(nameof(Reservation), id);
        return ReservationResponse.From(reservation);
    }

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
        var customerId = request.CustomerId!.Value;
        if (!await db.Customers.AnyAsync(c => c.Id == customerId, ct))
            throw new NotFoundException(nameof(Customer), customerId);

        var table = await db.Tables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TableId, ct)
                    ?? throw new NotFoundException(nameof(Table), request.TableId!.Value);
        var restaurant = await db.Restaurants.AsNoTracking().FirstAsync(r => r.Id == table.RestaurantId, ct);

        var duration = request.DurationMinutes is { } minutes
            ? TimeSpan.FromMinutes(minutes)
            : ReservationRules.DefaultDuration;

        var startsAt = ChainTime.ToLocal(request.StartsAt!.Value);
        var tableBookings = await LoadActiveBookingsNearAsync(table.Id, startsAt, duration, ct);

        var reservation = Reservation.Create(
            customerId, table, restaurant, startsAt, duration, request.GuestCount!.Value, tableBookings, clock);
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync(ct);

        return CreatedAtRoute(nameof(GetReservation), new { id = reservation.Id }, ReservationResponse.From(reservation));
    }

    /// <summary>Changes a reservation's table, start, duration or guest count.</summary>
    /// <remarks>
    /// Allowed only while the reservation is Created or Confirmed and has not started (422 otherwise).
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
    public async Task<ReservationResponse> Update(int id, UpdateReservationRequest request, CancellationToken ct)
    {
        var reservation = await Find(id, ct);

        var table = await db.Tables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TableId, ct)
                    ?? throw new NotFoundException(nameof(Table), request.TableId!.Value);
        var restaurant = await db.Restaurants.AsNoTracking().FirstAsync(r => r.Id == reservation.RestaurantId, ct);

        var duration = TimeSpan.FromMinutes(request.DurationMinutes!.Value);
        var startsAt = ChainTime.ToLocal(request.StartsAt!.Value);
        var tableBookings = await LoadActiveBookingsNearAsync(table.Id, startsAt, duration, ct, excludeId: id);

        reservation.Update(table, restaurant, startsAt, duration, request.GuestCount!.Value, tableBookings, clock);
        await db.SaveChangesAsync(ct);
        return ReservationResponse.From(reservation);
    }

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
        var reservation = await Find(id, ct);
        db.Reservations.Remove(reservation);
        await db.SaveChangesAsync(ct);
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
    public Task<ReservationResponse> Confirm(int id, CancellationToken ct) =>
        Transition(id, r => r.Confirm(clock), ct);

    /// <summary>Cancels a Created or Confirmed reservation. Allowed only before the start; frees the table.</summary>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ReservationResponse> Cancel(int id, CancellationToken ct) =>
        Transition(id, r => r.Cancel(clock), ct);

    /// <summary>Marks a Created or Confirmed reservation as a no-show. Allowed only at or after the start; frees the table.</summary>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/no-show")]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ReservationResponse> MarkNoShow(int id, CancellationToken ct) =>
        Transition(id, r => r.MarkNoShow(clock), ct);

    /// <summary>Marks a Confirmed reservation as completed, e.g. a visit without an order.</summary>
    /// <param name="id">Reservation id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/complete")]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<ReservationResponse> Complete(int id, CancellationToken ct) =>
        Transition(id, r => r.Complete(), ct);

    private async Task<ReservationResponse> Transition(int id, Action<Reservation> change, CancellationToken ct)
    {
        var reservation = await Find(id, ct);
        change(reservation);
        await db.SaveChangesAsync(ct);
        return ReservationResponse.From(reservation);
    }

    private async Task<Reservation> Find(int id, CancellationToken ct) =>
        await db.Reservations.FirstOrDefaultAsync(r => r.Id == id, ct)
        ?? throw new NotFoundException(nameof(Reservation), id);

    /// <summary>
    /// Loads the table's active reservations that could conflict with the slot. The SQL filter is a coarse
    /// window (no booking is longer than the maximum duration); the domain rule makes the exact decision.
    /// A non-zero <c>excludeId</c> leaves that reservation out, e.g. the one being edited.
    /// </summary>
    private Task<List<Reservation>> LoadActiveBookingsNearAsync(
        int tableId, DateTime startsAt, TimeSpan duration, CancellationToken ct, int excludeId = 0)
    {
        var windowStart = startsAt - ReservationRules.MaxDuration - ReservationRules.CleaningBuffer;
        var windowEnd = startsAt + duration + ReservationRules.CleaningBuffer;
        return db.Reservations.AsNoTracking()
            .Where(r => r.TableId == tableId
                        && r.Id != excludeId
                        && (r.Status == ReservationStatus.Created || r.Status == ReservationStatus.Confirmed)
                        && r.StartsAt > windowStart && r.StartsAt < windowEnd)
            .ToListAsync(ct);
    }
}

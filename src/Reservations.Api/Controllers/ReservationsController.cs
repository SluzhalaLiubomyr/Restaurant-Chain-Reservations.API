using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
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
    /// and the start may not be in the past nor more than 30 days ahead.
    /// </remarks>
    /// <param name="request">Customer, table, start, optional duration (default 120 min) and guest count.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost]
    [ProducesResponseType<ReservationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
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

        var reservation = Reservation.Create(
            customerId, table, restaurant, request.StartsAt!.Value, duration, request.GuestCount!.Value, clock);
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync(ct);

        return CreatedAtRoute(nameof(GetReservation), new { id = reservation.Id }, ReservationResponse.From(reservation));
    }
}

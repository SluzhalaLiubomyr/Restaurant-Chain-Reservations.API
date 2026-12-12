using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Controllers;

/// <summary>Search for free tables. All times are Europe/Kyiv local time.</summary>
[ApiController]
[Route("restaurants/{restaurantId:int}/available-tables")]
[Produces("application/json")]
public sealed class AvailabilityController(AppDbContext db, TimeProvider clock) : ControllerBase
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
    public async Task<IReadOnlyList<TableResponse>> Search(
        int restaurantId, [FromQuery] AvailableTablesQuery query, CancellationToken ct)
    {
        var restaurant = await db.Restaurants.AsNoTracking().FirstOrDefaultAsync(r => r.Id == restaurantId, ct)
                         ?? throw new NotFoundException(nameof(Restaurant), restaurantId);

        var startsAt = query.Date!.Value.ToDateTime(query.Time!.Value);
        var duration = query.Duration is { } minutes
            ? TimeSpan.FromMinutes(minutes)
            : ReservationRules.DefaultDuration;
        var guests = query.Guests!.Value;
        var excludeId = query.ExcludeReservationId ?? 0;

        var tables = await db.Tables.AsNoTracking()
            .Where(t => t.RestaurantId == restaurantId && t.Seats >= guests)
            .ToListAsync(ct);

        // Coarse SQL window (no booking is longer than the maximum duration); the domain rule decides exactly.
        var windowStart = startsAt - ReservationRules.MaxDuration - ReservationRules.CleaningBuffer;
        var windowEnd = startsAt + duration + ReservationRules.CleaningBuffer;
        var bookings = tables.Count == 0
            ? []
            : await db.Reservations.AsNoTracking()
                .Where(r => r.RestaurantId == restaurantId
                            && (r.Status == ReservationStatus.Created || r.Status == ReservationStatus.Confirmed)
                            && r.StartsAt > windowStart && r.StartsAt < windowEnd
                            && r.Id != excludeId)
                .ToListAsync(ct);

        var available = ReservationRules.FindAvailableTables(
            restaurant, tables, bookings, startsAt, duration, guests, clock);
        return available.Select(TableResponse.From).ToList();
    }
}

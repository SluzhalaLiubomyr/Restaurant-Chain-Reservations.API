using Microsoft.EntityFrameworkCore;
using Reservations.Application.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.Availability;

/// <summary>Search for free tables. The rules are in <see cref="ReservationRules"/>; this loads the data.</summary>
public sealed class AvailabilityService(AppDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<TableResponse>> SearchAsync(
        int restaurantId, AvailableTablesQuery query, CancellationToken ct)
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

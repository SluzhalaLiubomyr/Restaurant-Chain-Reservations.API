using Microsoft.EntityFrameworkCore;
using Reservations.Application.Contracts;
using Reservations.Domain.Common;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.Reservations;

/// <summary>Books, edits and moves reservations through their statuses. Rules are on <see cref="Reservation"/>;
/// this loads and saves.</summary>
public sealed class ReservationService(AppDbContext db, TimeProvider clock)
{
    public async Task<PagedResponse<ReservationListItem>> ListAsync(ReservationListQuery query, CancellationToken ct)
    {
        var reservations = db.Reservations.AsNoTracking();

        if (query.RestaurantId is { } restaurantId)
        {
            if (!await db.Restaurants.AnyAsync(r => r.Id == restaurantId, ct))
                throw new NotFoundException(nameof(Restaurant), restaurantId);
            reservations = reservations.Where(r => r.RestaurantId == restaurantId);
        }

        if (query.Date is { } date)
        {
            // A half-open range rather than a date cast, so the (restaurant_id, starts_at) index is usable.
            var dayStart = date.ToDateTime(TimeOnly.MinValue);
            var nextDayStart = dayStart.AddDays(1);
            reservations = reservations.Where(r => r.StartsAt >= dayStart && r.StartsAt < nextDayStart);
        }

        if (query.Status is { } status)
            reservations = reservations.Where(r => r.Status == status);

        var total = await reservations.CountAsync(ct);

        var rows = await (
                from r in reservations
                join c in db.Customers on r.CustomerId equals c.Id
                join t in db.Tables on r.TableId equals t.Id
                orderby r.StartsAt, r.Id
                select new
                {
                    r.Id, r.RestaurantId, r.CustomerId, CustomerName = c.Name, r.TableId, TableNumber = t.Number,
                    r.StartsAt, r.Duration, r.GuestCount, r.Status,
                    OrderId = db.Orders.Where(o => o.ReservationId == r.Id).Select(o => (int?)o.Id).FirstOrDefault(),
                })
            .Skip(query.Skip)
            .Take(query.PageSize)
            .ToListAsync(ct);

        var items = rows
            .Select(x => new ReservationListItem(
                x.Id, x.RestaurantId, x.CustomerId, x.CustomerName, x.TableId, x.TableNumber,
                x.StartsAt, x.StartsAt + x.Duration, (int)x.Duration.TotalMinutes, x.GuestCount, x.Status,
                x.OrderId))
            .ToList();

        return new PagedResponse<ReservationListItem>(items, query.Page, query.PageSize, total);
    }

    public async Task<ReservationResponse> GetAsync(int id, CancellationToken ct)
    {
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct)
                          ?? throw new NotFoundException(nameof(Reservation), id);
        return await ToResponseAsync(reservation, ct);
    }

    public async Task<ReservationResponse> CreateAsync(CreateReservationRequest request, CancellationToken ct)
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

        return await ToResponseAsync(reservation, ct);
    }

    public async Task<ReservationResponse> UpdateAsync(int id, UpdateReservationRequest request, CancellationToken ct)
    {
        var reservation = await FindAsync(id, ct);
        var table = await db.Tables.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TableId, ct)
                    ?? throw new NotFoundException(nameof(Table), request.TableId!.Value);
        var restaurant = await db.Restaurants.AsNoTracking().FirstAsync(r => r.Id == reservation.RestaurantId, ct);

        var duration = TimeSpan.FromMinutes(request.DurationMinutes!.Value);
        var startsAt = ChainTime.ToLocal(request.StartsAt!.Value);
        var tableBookings = await LoadActiveBookingsNearAsync(table.Id, startsAt, duration, ct, excludeId: id);

        reservation.Update(table, restaurant, startsAt, duration, request.GuestCount!.Value, tableBookings, clock);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(reservation, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var reservation = await FindAsync(id, ct);
        db.Reservations.Remove(reservation);
        await db.SaveChangesAsync(ct);
    }

    public Task<ReservationResponse> ConfirmAsync(int id, CancellationToken ct) =>
        TransitionAsync(id, r => r.Confirm(clock), ct);

    public Task<ReservationResponse> CancelAsync(int id, CancellationToken ct) =>
        TransitionAsync(id, r => r.Cancel(clock), ct);

    public Task<ReservationResponse> MarkNoShowAsync(int id, CancellationToken ct) =>
        TransitionAsync(id, r => r.MarkNoShow(clock), ct);

    public Task<ReservationResponse> CompleteAsync(int id, CancellationToken ct) =>
        TransitionAsync(id, r => r.Complete(), ct);

    /// <param name="id">Reservation id.</param>
    /// <param name="change">The domain transition.</param>
    /// <param name="ct">Cancellation token.</param>
    private async Task<ReservationResponse> TransitionAsync(int id, Action<Reservation> change, CancellationToken ct)
    {
        var reservation = await FindAsync(id, ct);
        change(reservation);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(reservation, ct);
    }

    /// <summary>The response for a reservation, with the customer's name, the table number and the order id.</summary>
    private async Task<ReservationResponse> ToResponseAsync(Reservation reservation, CancellationToken ct)
    {
        var extra = await (
                from c in db.Customers
                from t in db.Tables
                where c.Id == reservation.CustomerId && t.Id == reservation.TableId
                select new
                {
                    CustomerName = c.Name,
                    TableNumber = t.Number,
                    OrderId = db.Orders.Where(o => o.ReservationId == reservation.Id).Select(o => (int?)o.Id).FirstOrDefault(),
                })
            .FirstAsync(ct);
        return ReservationResponse.From(reservation, extra.CustomerName, extra.TableNumber, extra.OrderId);
    }

    private async Task<Reservation> FindAsync(int id, CancellationToken ct) =>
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

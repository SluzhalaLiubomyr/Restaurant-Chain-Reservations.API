using Microsoft.EntityFrameworkCore;
using Reservations.Application.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.Orders;

/// <summary>Opens, edits and closes orders. Rules are on <see cref="Order"/>; this loads and saves.</summary>
public sealed class OrderService(AppDbContext db, TimeProvider clock)
{
    public async Task<OrderResponse> CreateAsync(int reservationId, CreateOrderRequest request, CancellationToken ct)
    {
        // Tracked, so its xmin is checked when the order is saved (see below).
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw new NotFoundException(nameof(Reservation), reservationId);
        var restaurant = await db.Restaurants.AsNoTracking().FirstAsync(r => r.Id == reservation.RestaurantId, ct);
        var waiterId = request.WaiterId!.Value;
        var waiter = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == waiterId, ct)
                     ?? throw new NotFoundException(nameof(Employee), waiterId);

        var completedVisits = await db.Reservations
            .CountAsync(OrderRules.LoyaltyVisitsOf(reservation.CustomerId, reservation.RestaurantId), ct);

        var order = Order.Create(reservation, restaurant, waiter, completedVisits, clock);
        db.Orders.Add(order);
        // Order.Create set reservation.HasOrder, so the reservation row is updated in the same transaction and its
        // xmin is checked: if it was cancelled, edited or otherwise changed since it was read, nothing is saved and
        // the request fails with 409. It also bumps xmin, so a cancel that read the reservation before this order
        // existed fails with 409 instead of cancelling a reservation that now has an order.
        await db.SaveChangesAsync(ct);

        return await ToResponseAsync(order, ct);
    }

    public async Task<PagedResponse<OrderListItem>> ListAsync(OrderListQuery query, CancellationToken ct)
    {
        var orders = db.Orders.AsNoTracking();
        var reservations = db.Reservations.AsNoTracking();

        if (query.RestaurantId is { } restaurantId)
        {
            if (!await db.Restaurants.AnyAsync(r => r.Id == restaurantId, ct))
                throw new NotFoundException(nameof(Restaurant), restaurantId);
            orders = orders.Where(o => o.RestaurantId == restaurantId);
        }

        if (query.WaiterId is { } waiterId)
        {
            if (!await db.Employees.AnyAsync(e => e.Id == waiterId, ct))
                throw new NotFoundException(nameof(Employee), waiterId);
            orders = orders.Where(o => o.WaiterId == waiterId);
        }

        if (query.Status is { } status)
            orders = orders.Where(o => o.Status == status);

        if (query.Date is { } date)
        {
            // A half-open range rather than a date cast, so the reservations' starts_at indexes are usable.
            var dayStart = date.ToDateTime(TimeOnly.MinValue);
            var nextDayStart = dayStart.AddDays(1);
            reservations = reservations.Where(r => r.StartsAt >= dayStart && r.StartsAt < nextDayStart);
        }

        var matching =
            from o in orders
            join r in reservations on o.ReservationId equals r.Id
            select new { Order = o, Reservation = r };

        var total = await matching.CountAsync(ct);

        var items = await (
                from x in matching
                join c in db.Customers on x.Reservation.CustomerId equals c.Id
                join t in db.Tables on x.Reservation.TableId equals t.Id
                join w in db.Employees on x.Order.WaiterId equals w.Id
                orderby x.Order.CreatedAt descending, x.Order.Id descending
                select new OrderListItem(
                    x.Order.Id, x.Order.ReservationId, x.Order.RestaurantId, c.Name, t.Number,
                    x.Reservation.StartsAt, x.Order.WaiterId, w.Name, x.Order.Status, x.Order.CreatedAt,
                    x.Order.ClosedAt, x.Order.Items.Count, x.Order.Subtotal, x.Order.DiscountPercent,
                    x.Order.Total))
            .Skip(query.Skip)
            .Take(query.PageSize)
            .ToListAsync(ct);

        return new PagedResponse<OrderListItem>(items, query.Page, query.PageSize, total);
    }

    public async Task<OrderResponse> GetForReservationAsync(int reservationId, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.ReservationId == reservationId, ct);
        if (order is not null)
            return await ToResponseAsync(order, ct);

        if (!await db.Reservations.AnyAsync(r => r.Id == reservationId, ct))
            throw new NotFoundException(nameof(Reservation), reservationId);
        throw new NotFoundException(nameof(Order), reservationId, $"Reservation {reservationId} has no order yet.");
    }

    public async Task<OrderResponse> GetAsync(int id, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id, ct)
                    ?? throw new NotFoundException(nameof(Order), id);
        return await ToResponseAsync(order, ct);
    }

    public async Task<OrderResponse> UpdateAsync(int id, UpdateOrderRequest request, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var waiterId = request.WaiterId!.Value;
        var waiter = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == waiterId, ct)
                     ?? throw new NotFoundException(nameof(Employee), waiterId);

        order.ChangeWaiter(waiter);
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == order.ReservationId, ct)
                          ?? throw new NotFoundException(nameof(Reservation), order.ReservationId);
        order.Delete(reservation);
        // Every FK is Restrict, so the lines are deleted explicitly. The order's DELETE and the reservation's
        // UPDATE (it no longer has an order) are both checked against xmin, in one transaction.
        db.OrderItems.RemoveRange(order.Items);
        db.Orders.Remove(order);
        await db.SaveChangesAsync(ct);
    }

    public async Task<OrderResponse> CloseAsync(int id, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == order.ReservationId, ct)
                          ?? throw new NotFoundException(nameof(Reservation), order.ReservationId);

        order.Close(reservation, clock);
        // One SaveChanges: the order and the reservation are updated in the same transaction.
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    public async Task<OrderResponse> AddItemAsync(int id, AddOrderItemRequest request, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var menuItemId = request.MenuItemId!.Value;
        var menuItem = await db.MenuItems.AsNoTracking().FirstOrDefaultAsync(m => m.Id == menuItemId, ct)
                       ?? throw new NotFoundException(nameof(MenuItem), menuItemId);

        order.AddItem(menuItem, request.Quantity!.Value);
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    public async Task<OrderResponse> ChangeItemAsync(
        int id, int itemId, ChangeOrderItemRequest request, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        order.ChangeItemQuantity(itemId, request.Quantity!.Value);
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    public async Task<OrderResponse> RemoveItemAsync(int id, int itemId, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var line = order.RemoveItem(itemId);
        // Every FK is Restrict, so EF won't delete an orphaned line by itself.
        db.OrderItems.Remove(line);
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    /// <summary>Loads an order with its lines, tracked for changes.</summary>
    private async Task<Order> FindForUpdateAsync(int id, CancellationToken ct) =>
        await db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id, ct)
        ?? throw new NotFoundException(nameof(Order), id);

    /// <summary>
    /// Saves a change to an order. The order row is always updated, even when only its lines changed, so the
    /// UPDATE checks the row's <c>xmin</c>: if another request changed the order since it was loaded, nothing is
    /// saved and the request fails with 409 instead of silently overwriting the other change.
    /// </summary>
    private async Task SaveOrderAsync(Order order, CancellationToken ct)
    {
        db.Entry(order).Property(o => o.Status).IsModified = true;
        await db.SaveChangesAsync(ct);
    }

    private async Task<OrderResponse> ToResponseAsync(Order order, CancellationToken ct)
    {
        var menuItemIds = order.Items.Select(i => i.MenuItemId).Distinct().ToList();
        var names = menuItemIds.Count == 0
            ? new Dictionary<int, string>()
            : await db.MenuItems.AsNoTracking()
                .Where(m => menuItemIds.Contains(m.Id))
                .ToDictionaryAsync(m => m.Id, m => m.Name, ct);
        return OrderResponse.From(order, names);
    }
}

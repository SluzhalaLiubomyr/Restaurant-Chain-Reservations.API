using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reservations.Api.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Api.Controllers;

/// <summary>Orders (bills) for reservations. Money is UAH; times are Europe/Kyiv local time.</summary>
[ApiController]
[Route("orders")]
[Produces("application/json")]
public sealed class OrdersController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    /// <summary>Opens an order for a reservation, served by a waiter.</summary>
    /// <remarks>
    /// Returns 422 when a business rule is broken: the reservation must be Confirmed, today must be the day of
    /// the reservation (the restaurant's opening day: past midnight, until closing, still counts as the evening
    /// before), the employee must be a waiter (not a manager) of the reservation's restaurant, and the
    /// reservation may not already have an order (409 if a concurrent request opened one first, or changed the
    /// reservation, e.g. cancelled it, while the order was being opened).
    /// A customer with 5 or more visits at this restaurant completed by closing an order gets a 10% discount,
    /// fixed when the order is opened. Visits completed by hand, without an order, don't count.
    /// </remarks>
    /// <param name="reservationId">The reservation to serve.</param>
    /// <param name="request">The serving waiter.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("/reservations/{reservationId:int}/order")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<OrderResponse>> Create(
        int reservationId, CreateOrderRequest request, CancellationToken ct)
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

        return CreatedAtRoute(nameof(GetOrder), new { id = order.Id }, await ToResponseAsync(order, ct));
    }

    /// <summary>Lists orders page by page, newest first, with the customer's name, the table number, the waiter's
    /// name and the totals. Use <c>GET /orders/{id}</c> for an order's lines.</summary>
    /// <remarks>
    /// Filters are optional and combine: restaurant, waiter, day of the visit (the reservation's start day,
    /// Europe/Kyiv) and status. <c>totalCount</c> is the number of orders matching the filters across all pages.
    /// Returns 404 for an unknown restaurant or waiter and 400 for invalid filters or paging (pageSize is at most 100).
    /// </remarks>
    /// <param name="query">Optional restaurant, waiter, date and status filters, page and page size.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet]
    [ProducesResponseType<PagedResponse<OrderListItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<PagedResponse<OrderListItem>> List([FromQuery] OrderListQuery query, CancellationToken ct)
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

    /// <summary>Gets the order of a reservation, with its lines, subtotal, discount and total.</summary>
    /// <remarks>
    /// Returns 404 both when the reservation doesn't exist and when it has no order yet; the problem detail
    /// tells the two apart ("Reservation with id … was not found." vs "Reservation … has no order yet.").
    /// </remarks>
    /// <param name="reservationId">The reservation whose order to get.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("/reservations/{reservationId:int}/order")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<OrderResponse> GetForReservation(int reservationId, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.ReservationId == reservationId, ct);
        if (order is not null)
            return await ToResponseAsync(order, ct);

        if (!await db.Reservations.AnyAsync(r => r.Id == reservationId, ct))
            throw new NotFoundException(nameof(Reservation), reservationId);
        throw new NotFoundException(nameof(Order), reservationId, $"Reservation {reservationId} has no order yet.");
    }

    /// <summary>Gets an order with its lines, subtotal, discount and total.</summary>
    /// <param name="id">Order id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetOrder))]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<OrderResponse> GetOrder(int id, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id, ct)
                    ?? throw new NotFoundException(nameof(Order), id);
        return await ToResponseAsync(order, ct);
    }

    /// <summary>Edits an open order: hands it to another waiter.</summary>
    /// <remarks>
    /// The waiter must be a waiter (not a manager) of the reservation's restaurant (422 otherwise).
    /// A closed order can't be edited (422). A concurrent change to the same order returns 409.
    /// </remarks>
    /// <param name="id">Order id.</param>
    /// <param name="request">The new waiter.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<OrderResponse> Update(int id, UpdateOrderRequest request, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var waiterId = request.WaiterId!.Value;
        var waiter = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == waiterId, ct)
                     ?? throw new NotFoundException(nameof(Employee), waiterId);

        order.ChangeWaiter(waiter);
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    /// <summary>Deletes an open order with its lines. The reservation stays Confirmed.</summary>
    /// <remarks>A closed order is part of the history and can't be deleted (422).</remarks>
    /// <param name="id">Order id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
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
        return NoContent();
    }

    /// <summary>Closes an order: the bill becomes final and the reservation becomes Completed.</summary>
    /// <remarks>
    /// Records the closing time (Europe/Kyiv) used by the reports. An order with no dishes, or one that is
    /// already closed, returns 422. After closing, every change to the order is refused with 422.
    /// </remarks>
    /// <param name="id">Order id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/close")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<OrderResponse> Close(int id, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var reservation = await db.Reservations.FirstOrDefaultAsync(r => r.Id == order.ReservationId, ct)
                          ?? throw new NotFoundException(nameof(Reservation), order.ReservationId);

        order.Close(reservation, clock);
        // One SaveChanges: the order and the reservation are updated in the same transaction.
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    /// <summary>Adds a dish to an open order and returns the updated order.</summary>
    /// <remarks>
    /// The dish must be available and on the menu of the order's restaurant (422 otherwise). Its current menu
    /// price is copied into the line and later price changes don't affect it. Adding a dish that is already in
    /// the order adds to that line's quantity at the price it was first added at. Subtotal, discount and total
    /// are recalculated, rounded to kopecks.
    /// </remarks>
    /// <param name="id">Order id.</param>
    /// <param name="request">The dish and how many portions.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPost("{id:int}/items")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<OrderResponse> AddItem(int id, AddOrderItemRequest request, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var menuItemId = request.MenuItemId!.Value;
        var menuItem = await db.MenuItems.AsNoTracking().FirstOrDefaultAsync(m => m.Id == menuItemId, ct)
                       ?? throw new NotFoundException(nameof(MenuItem), menuItemId);

        order.AddItem(menuItem, request.Quantity!.Value);
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    /// <summary>Changes the quantity of a line of an open order and returns the updated order.</summary>
    /// <remarks>The line keeps the unit price it locked in when the dish was added.</remarks>
    /// <param name="id">Order id.</param>
    /// <param name="itemId">Order line id.</param>
    /// <param name="request">The new quantity.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpPatch("{id:int}/items/{itemId:int}")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<OrderResponse> ChangeItem(int id, int itemId, ChangeOrderItemRequest request, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        order.ChangeItemQuantity(itemId, request.Quantity!.Value);
        await SaveOrderAsync(order, ct);
        return await ToResponseAsync(order, ct);
    }

    /// <summary>Removes a line from an open order and returns the updated order.</summary>
    /// <param name="id">Order id.</param>
    /// <param name="itemId">Order line id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}/items/{itemId:int}")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<OrderResponse> RemoveItem(int id, int itemId, CancellationToken ct)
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

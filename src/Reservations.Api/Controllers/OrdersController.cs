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
    /// the reservation, the employee must be a waiter (not a manager) of the reservation's restaurant, and the
    /// reservation may not already have an order (409 if a concurrent request opened one first).
    /// A customer with 5 or more completed visits at this restaurant gets a 10% discount, fixed when the order
    /// is opened.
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
        var reservation = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reservationId, ct)
                          ?? throw new NotFoundException(nameof(Reservation), reservationId);
        var waiterId = request.WaiterId!.Value;
        var waiter = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == waiterId, ct)
                     ?? throw new NotFoundException(nameof(Employee), waiterId);

        var existingOrderId = await db.Orders
            .Where(o => o.ReservationId == reservationId)
            .Select(o => (int?)o.Id)
            .FirstOrDefaultAsync(ct);
        if (existingOrderId is not null)
            throw new BusinessRuleException($"Reservation {reservationId} already has order {existingOrderId}.");

        var completedVisits = await db.Reservations
            .CountAsync(OrderRules.LoyaltyVisitsOf(reservation.CustomerId, reservation.RestaurantId), ct);

        var order = Order.Create(reservation, waiter, completedVisits, clock);
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);

        return CreatedAtRoute(nameof(GetOrder), new { id = order.Id }, await ToResponseAsync(order, ct));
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
        await db.SaveChangesAsync(ct);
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
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<OrderResponse> ChangeItem(int id, int itemId, ChangeOrderItemRequest request, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        order.ChangeItemQuantity(itemId, request.Quantity!.Value);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(order, ct);
    }

    /// <summary>Removes a line from an open order and returns the updated order.</summary>
    /// <param name="id">Order id.</param>
    /// <param name="itemId">Order line id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}/items/{itemId:int}")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<OrderResponse> RemoveItem(int id, int itemId, CancellationToken ct)
    {
        var order = await FindForUpdateAsync(id, ct);
        var line = order.RemoveItem(itemId);
        // Every FK is Restrict, so EF won't delete an orphaned line by itself.
        db.OrderItems.Remove(line);
        await db.SaveChangesAsync(ct);
        return await ToResponseAsync(order, ct);
    }

    /// <summary>Loads an order with its lines, tracked for changes.</summary>
    private async Task<Order> FindForUpdateAsync(int id, CancellationToken ct) =>
        await db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id, ct)
        ?? throw new NotFoundException(nameof(Order), id);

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

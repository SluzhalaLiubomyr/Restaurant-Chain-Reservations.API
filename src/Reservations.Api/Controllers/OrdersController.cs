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

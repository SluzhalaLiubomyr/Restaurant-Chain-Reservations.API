using Microsoft.AspNetCore.Mvc;
using Reservations.Application.Contracts;
using Reservations.Application.Orders;

namespace Reservations.Api.Controllers;

/// <summary>Orders (bills) for reservations. Money is UAH; times are Europe/Kyiv local time.</summary>
[ApiController]
[Route("orders")]
[Produces("application/json")]
public sealed class OrdersController(OrderService orders) : ControllerBase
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
        var order = await orders.CreateAsync(reservationId, request, ct);
        return CreatedAtRoute(nameof(GetOrder), new { id = order.Id }, order);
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
    public Task<PagedResponse<OrderListItem>> List([FromQuery] OrderListQuery query, CancellationToken ct) =>
        orders.ListAsync(query, ct);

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
    public Task<OrderResponse> GetForReservation(int reservationId, CancellationToken ct) =>
        orders.GetForReservationAsync(reservationId, ct);

    /// <summary>Gets an order with its lines, subtotal, discount and total.</summary>
    /// <param name="id">Order id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpGet("{id:int}", Name = nameof(GetOrder))]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<OrderResponse> GetOrder(int id, CancellationToken ct) => orders.GetAsync(id, ct);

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
    public Task<OrderResponse> Update(int id, UpdateOrderRequest request, CancellationToken ct) =>
        orders.UpdateAsync(id, request, ct);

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
        await orders.DeleteAsync(id, ct);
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
    public Task<OrderResponse> Close(int id, CancellationToken ct) => orders.CloseAsync(id, ct);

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
    public Task<OrderResponse> AddItem(int id, AddOrderItemRequest request, CancellationToken ct) =>
        orders.AddItemAsync(id, request, ct);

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
    public Task<OrderResponse> ChangeItem(int id, int itemId, ChangeOrderItemRequest request, CancellationToken ct) =>
        orders.ChangeItemAsync(id, itemId, request, ct);

    /// <summary>Removes a line from an open order and returns the updated order.</summary>
    /// <param name="id">Order id.</param>
    /// <param name="itemId">Order line id.</param>
    /// <param name="ct">Cancellation token.</param>
    [HttpDelete("{id:int}/items/{itemId:int}")]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public Task<OrderResponse> RemoveItem(int id, int itemId, CancellationToken ct) =>
        orders.RemoveItemAsync(id, itemId, ct);
}

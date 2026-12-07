using System.ComponentModel.DataAnnotations;
using Reservations.Domain.Entities;
using Reservations.Domain.Rules;

namespace Reservations.Api.Contracts;

/// <summary>Body for opening an order for a reservation.</summary>
/// <param name="WaiterId">The waiter serving the table; must be a waiter of the reservation's restaurant.</param>
public sealed record CreateOrderRequest([Required, Range(1, int.MaxValue)] int? WaiterId);

/// <summary>Body for editing an open order. The waiter is the only field that can change: lines have their own
/// endpoints, and the discount is fixed when the order is opened.</summary>
/// <param name="WaiterId">The waiter now serving the table; must be a waiter of the reservation's restaurant.</param>
public sealed record UpdateOrderRequest([Required, Range(1, int.MaxValue)] int? WaiterId);

/// <summary>Body for adding a dish to an order.</summary>
/// <param name="MenuItemId">An available dish from the menu of the order's restaurant.</param>
/// <param name="Quantity">Portions to add, 1–1000. If the dish is already in the order, they are added to its line.</param>
public sealed record AddOrderItemRequest(
    [Required, Range(1, int.MaxValue)] int? MenuItemId,
    [Required, Range(1, OrderRules.MaxQuantity)] int? Quantity);

/// <summary>Body for changing the quantity of an order line.</summary>
/// <param name="Quantity">The line's new quantity, 1–1000. To drop the dish, delete the line instead.</param>
public sealed record ChangeOrderItemRequest([Required, Range(1, OrderRules.MaxQuantity)] int? Quantity);

/// <summary>One line of an order.</summary>
/// <param name="Id">Order line id.</param>
/// <param name="MenuItemId">The dish.</param>
/// <param name="MenuItemName">The dish's current name on the menu.</param>
/// <param name="Quantity">How many portions.</param>
/// <param name="UnitPrice">Price per portion in UAH, locked when the dish was added.</param>
/// <param name="LineTotal">Quantity × unit price in UAH.</param>
public sealed record OrderItemResponse(
    int Id, int MenuItemId, string MenuItemName, int Quantity, decimal UnitPrice, decimal LineTotal);

/// <summary>An order with its lines and totals. Money is UAH; times are Europe/Kyiv local time.</summary>
/// <param name="Id">Order id.</param>
/// <param name="ReservationId">The reservation being served.</param>
/// <param name="RestaurantId">The reservation's restaurant.</param>
/// <param name="WaiterId">The serving waiter.</param>
/// <param name="Status">Open or Closed.</param>
/// <param name="CreatedAt">When the order was opened.</param>
/// <param name="ClosedAt">When the order was closed, or null while it is open.</param>
/// <param name="Items">The order's lines.</param>
/// <param name="Subtotal">Sum of the line totals.</param>
/// <param name="DiscountPercent">Loyalty discount: 10 once the customer has 5 completed visits at the restaurant, otherwise 0.</param>
/// <param name="DiscountAmount">The discount in UAH, rounded to kopecks.</param>
/// <param name="Total">Subtotal minus the discount.</param>
public sealed record OrderResponse(
    int Id, int ReservationId, int RestaurantId, int WaiterId, OrderStatus Status,
    DateTime CreatedAt, DateTime? ClosedAt, IReadOnlyList<OrderItemResponse> Items,
    decimal Subtotal, decimal DiscountPercent, decimal DiscountAmount, decimal Total)
{
    /// <param name="o">The order, with its items loaded.</param>
    /// <param name="menuItemNames">Names of the order's dishes by menu item id.</param>
    public static OrderResponse From(Order o, IReadOnlyDictionary<int, string> menuItemNames) => new(
        o.Id, o.ReservationId, o.RestaurantId, o.WaiterId, o.Status, o.CreatedAt, o.ClosedAt,
        o.Items
            .OrderBy(i => i.Id)
            .Select(i => new OrderItemResponse(
                i.Id, i.MenuItemId, menuItemNames.GetValueOrDefault(i.MenuItemId, ""), i.Quantity, i.UnitPrice, i.LineTotal))
            .ToList(),
        o.Subtotal, o.DiscountPercent, o.DiscountAmount, o.Total);
}

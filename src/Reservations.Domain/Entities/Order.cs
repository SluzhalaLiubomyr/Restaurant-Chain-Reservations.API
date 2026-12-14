using Reservations.Domain.Common;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;

namespace Reservations.Domain.Entities;

/// <summary>
/// The bill for one reservation, served by one waiter. There is at most one order per reservation.
/// <see cref="RestaurantId"/> is copied from the reservation. Times are Kyiv local time; money is UAH.
/// </summary>
/// <remarks>
/// The loyalty discount (rule 10) is decided once, when the order is created, and is not recalculated later.
/// <see cref="Subtotal"/> and <see cref="Total"/> are stored and recalculated whenever the lines change.
/// </remarks>
public class Order
{
    private readonly List<OrderItem> _items = [];

    public int Id { get; private set; }
    public int ReservationId { get; private set; }
    public int RestaurantId { get; private set; }
    public int WaiterId { get; private set; }
    public OrderStatus Status { get; private set; }

    /// <summary>Discount in percent, 0 or 10.</summary>
    public decimal DiscountPercent { get; private set; }

    public DateTime CreatedAt { get; private set; }
    public DateTime? ClosedAt { get; private set; }

    /// <summary>Sum of the line totals, in UAH.</summary>
    public decimal Subtotal { get; private set; }

    /// <summary>Subtotal minus the discount, rounded to kopecks.</summary>
    public decimal Total { get; private set; }

    /// <summary>The discount in UAH.</summary>
    public decimal DiscountAmount => Subtotal - Total;

    public IReadOnlyCollection<OrderItem> Items => _items;

    private Order() { } // EF Core

    /// <summary>
    /// Opens an order for a reservation after checking rule 6 (the reservation is Confirmed and has no order yet,
    /// today is its day, and the waiter is a waiter of its restaurant) and setting the discount from rule 10.
    /// The reservation is marked as having an order: save it together with the new order.
    /// </summary>
    /// <param name="reservation">The reservation being served.</param>
    /// <param name="restaurant">The reservation's restaurant; its opening hours decide which day is "today".</param>
    /// <param name="waiter">The employee serving it.</param>
    /// <param name="completedVisits">The customer's visits at the reservation's restaurant that were completed by
    /// closing their order (see <see cref="OrderRules.LoyaltyVisitsOf"/>).</param>
    /// <param name="clock">Source of "now".</param>
    public static Order Create(
        Reservation reservation, Restaurant restaurant, Employee waiter, int completedVisits, TimeProvider clock)
    {
        OrderRules.EnsureReservationCanBeServed(reservation, restaurant, clock);
        OrderRules.EnsureWaiterCanServe(waiter, reservation.RestaurantId);

        var order = new Order
        {
            ReservationId = reservation.Id,
            RestaurantId = reservation.RestaurantId,
            WaiterId = waiter.Id,
            Status = OrderStatus.Open,
            DiscountPercent = OrderRules.DiscountPercentFor(completedVisits),
            CreatedAt = TruncateToMicroseconds(ChainTime.Now(clock)),
        };
        order.RecalculateTotals();
        reservation.OrderOpened();
        return order;
    }

    /// <summary>
    /// Adds a dish to the order. Rule 7: the dish must be available and on the menu of the order's restaurant.
    /// Rule 8: a new line copies the menu price as it is now. When the dish is already in the order, its existing
    /// line grows by <paramref name="quantity"/> and keeps the price it locked in when first added.
    /// </summary>
    /// <returns>The new or merged line.</returns>
    public OrderItem AddItem(MenuItem menuItem, int quantity)
    {
        EnsureOpen();
        OrderRules.EnsureQuantity(quantity);
        OrderRules.EnsureDishCanBeOrdered(menuItem, RestaurantId);

        var line = _items.FirstOrDefault(i => i.MenuItemId == menuItem.Id);
        if (line is null)
        {
            line = new OrderItem(menuItem.Id, quantity, menuItem.Price);
            _items.Add(line);
        }
        else
        {
            line.SetQuantity(OrderRules.EnsureQuantity(line.Quantity + quantity));
        }

        RecalculateTotals();
        return line;
    }

    /// <summary>Sets a line's quantity; the line keeps its locked unit price (rule 8).</summary>
    /// <exception cref="NotFoundException">The order has no line with <paramref name="itemId"/>.</exception>
    public OrderItem ChangeItemQuantity(int itemId, int quantity)
    {
        EnsureOpen();
        var line = FindItem(itemId);
        line.SetQuantity(OrderRules.EnsureQuantity(quantity));
        RecalculateTotals();
        return line;
    }

    /// <summary>Removes a line from the order.</summary>
    /// <returns>The removed line, so the caller can delete its row.</returns>
    /// <exception cref="NotFoundException">The order has no line with <paramref name="itemId"/>.</exception>
    public OrderItem RemoveItem(int itemId)
    {
        EnsureOpen();
        var line = FindItem(itemId);
        _items.Remove(line);
        RecalculateTotals();
        return line;
    }

    /// <summary>Hands an open order to another waiter of the same restaurant (rule 6).</summary>
    public void ChangeWaiter(Employee waiter)
    {
        EnsureOpen();
        OrderRules.EnsureWaiterCanServe(waiter, RestaurantId);
        WaiterId = waiter.Id;
    }

    /// <summary>
    /// Closes the order: the bill becomes final, <see cref="ClosedAt"/> is recorded and the reservation becomes
    /// Completed. An order with no lines can't be closed, and a closed order can't be closed again (rule 9).
    /// </summary>
    /// <param name="reservation">The order's reservation; it must still be Confirmed.</param>
    /// <param name="clock">Source of "now".</param>
    public void Close(Reservation reservation, TimeProvider clock)
    {
        EnsureOpen();
        EnsureIsOrderOf(reservation);
        if (_items.Count == 0)
            throw new BusinessRuleException($"Order {Id} has no dishes and can't be closed.");

        reservation.OrderClosed();
        Status = OrderStatus.Closed;
        ClosedAt = TruncateToMicroseconds(ChainTime.Now(clock));
    }

    /// <summary>
    /// Prepares the order for deletion. Rule 9: only an open order can be deleted; a closed order is part of the
    /// history. The reservation stays Confirmed and no longer has an order, so it can again be edited, cancelled
    /// or given a new order: save it together with the deletion.
    /// </summary>
    /// <param name="reservation">The order's reservation.</param>
    public void Delete(Reservation reservation)
    {
        EnsureOpen();
        EnsureIsOrderOf(reservation);
        reservation.OrderDeleted();
    }

    private void EnsureIsOrderOf(Reservation reservation)
    {
        if (reservation.Id != ReservationId)
            throw new ArgumentException(
                $"Reservation {reservation.Id} is not the reservation of order {Id} ({ReservationId}).",
                nameof(reservation));
    }

    private OrderItem FindItem(int itemId) =>
        _items.FirstOrDefault(i => i.Id == itemId) ?? throw new NotFoundException(nameof(OrderItem), itemId);

    /// <summary>Rule 9: a closed order cannot change.</summary>
    private void EnsureOpen()
    {
        if (Status != OrderStatus.Open)
            throw new BusinessRuleException($"Order {Id} is {Status} and can no longer be changed.");
    }

    /// <summary>PostgreSQL timestamps keep microseconds; .NET ticks are 100 ns.</summary>
    private static DateTime TruncateToMicroseconds(DateTime value) =>
        value.AddTicks(-(value.Ticks % (TimeSpan.TicksPerMillisecond / 1000)));

    private void RecalculateTotals()
    {
        Subtotal = Money.Round(_items.Sum(i => i.LineTotal));
        Total = Subtotal - Money.Round(Subtotal * DiscountPercent / 100m);
    }
}

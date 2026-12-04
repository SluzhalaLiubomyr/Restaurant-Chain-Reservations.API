using Reservations.Domain.Common;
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
    /// Opens an order for a reservation after checking rule 6 (the reservation is Confirmed, today is its day,
    /// and the waiter is a waiter of its restaurant) and setting the discount from rule 10.
    /// </summary>
    /// <param name="reservation">The reservation being served.</param>
    /// <param name="waiter">The employee serving it.</param>
    /// <param name="completedVisits">The customer's Completed reservations at the reservation's restaurant
    /// (see <see cref="OrderRules.LoyaltyVisitsOf"/>).</param>
    /// <param name="clock">Source of "now".</param>
    public static Order Create(Reservation reservation, Employee waiter, int completedVisits, TimeProvider clock)
    {
        OrderRules.EnsureReservationCanBeServed(reservation, clock);
        OrderRules.EnsureWaiterCanServe(waiter, reservation);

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
        return order;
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

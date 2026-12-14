using System.Linq.Expressions;
using Reservations.Domain.Common;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Rules;

/// <summary>
/// Business rules for orders and their lines. Each Ensure* method throws <see cref="BusinessRuleException"/> (422).
/// </summary>
public static class OrderRules
{
    /// <summary>Completed visits at a restaurant a customer needs for the loyalty discount (rule 10).</summary>
    public const int LoyaltyVisitThreshold = 5;

    /// <summary>The loyalty discount, in percent (rule 10).</summary>
    public const decimal LoyaltyDiscountPercent = 10.00m;

    /// <summary>
    /// Rule 6: an order can be opened only for a Confirmed reservation, and only on the restaurant's opening day
    /// the reservation starts in (Europe/Kyiv, from <paramref name="clock"/>). Days are opening days, not calendar
    /// days (see <see cref="Restaurant.OpeningDayOf"/>): at a restaurant open 18:00–02:00, a 00:30 booking on the
    /// 11th belongs to the 10th's evening, so its order can be opened from 02:00 on the 10th until 02:00 on the 11th.
    /// </summary>
    /// <param name="reservation">The reservation being served.</param>
    /// <param name="restaurant">The reservation's restaurant, for its opening hours.</param>
    /// <param name="clock">Source of "now".</param>
    public static void EnsureReservationCanBeServed(Reservation reservation, Restaurant restaurant, TimeProvider clock)
    {
        if (reservation.Status != ReservationStatus.Confirmed)
            throw new BusinessRuleException(
                $"An order can be opened only for a Confirmed reservation; this one is {reservation.Status}.");

        var today = restaurant.OpeningDayOf(ChainTime.Now(clock));
        var visitDay = restaurant.OpeningDayOf(reservation.StartsAt);
        if (today != visitDay)
            throw new BusinessRuleException(
                $"An order can be opened only on the day of the reservation ({visitDay:yyyy-MM-dd}); today is {today:yyyy-MM-dd}.");
    }

    /// <summary>
    /// Rule 6: the order is served by a waiter (not a manager) of the reservation's restaurant. Checked when the
    /// order is opened and again when it is handed to another waiter.
    /// </summary>
    /// <param name="waiter">The employee who would serve the order.</param>
    /// <param name="restaurantId">The restaurant of the reservation (and of the order).</param>
    public static void EnsureWaiterCanServe(Employee waiter, int restaurantId)
    {
        if (waiter.Position != EmployeePosition.Waiter)
            throw new BusinessRuleException(
                $"Employee {waiter.Id} is a {waiter.Position}; only a waiter can serve an order.");
        if (waiter.RestaurantId != restaurantId)
            throw new BusinessRuleException(
                $"Waiter {waiter.Id} works at restaurant {waiter.RestaurantId}, " +
                $"not at the reservation's restaurant {restaurantId}.");
    }

    /// <summary>
    /// Rule 10: the reservations that count as earlier visits for the loyalty discount: the customer's
    /// reservations at the given restaurant that were completed by closing their order. A visit completed by hand
    /// (<see cref="Reservation.Complete"/>, no order) doesn't count, so the discount can't be earned by marking
    /// empty bookings as completed. A Completed reservation with <see cref="Reservation.HasOrder"/> is exactly one
    /// whose order was closed: manual completion requires no order, and a closed order can't be deleted.
    /// Usable both in a database query and in memory.
    /// </summary>
    public static Expression<Func<Reservation, bool>> LoyaltyVisitsOf(int customerId, int restaurantId) =>
        r => r.CustomerId == customerId
             && r.RestaurantId == restaurantId
             && r.Status == ReservationStatus.Completed
             && r.HasOrder;

    /// <summary>Rule 10: 10% once the customer has at least 5 paid visits at the restaurant, otherwise 0%.</summary>
    public static decimal DiscountPercentFor(int completedVisits) =>
        completedVisits >= LoyaltyVisitThreshold ? LoyaltyDiscountPercent : 0.00m;

    /// <summary>Most portions of one dish on one order line.</summary>
    public const int MaxQuantity = 1000;

    /// <summary>Rule 7: only an available dish from the order's own restaurant can be added.</summary>
    public static void EnsureDishCanBeOrdered(MenuItem menuItem, int restaurantId)
    {
        if (menuItem.RestaurantId != restaurantId)
            throw new BusinessRuleException(
                $"Menu item {menuItem.Id} is on the menu of restaurant {menuItem.RestaurantId}, " +
                $"not of the order's restaurant {restaurantId}.");
        if (!menuItem.IsAvailable)
            throw new BusinessRuleException($"Menu item {menuItem.Id} ({menuItem.Name}) is currently unavailable.");
    }

    /// <summary>A line holds a whole number of portions, from 1 to <see cref="MaxQuantity"/>.</summary>
    public static int EnsureQuantity(int quantity)
    {
        if (quantity < 1 || quantity > MaxQuantity)
            throw new BusinessRuleException($"Quantity must be between 1 and {MaxQuantity}; got {quantity}.");
        return quantity;
    }
}

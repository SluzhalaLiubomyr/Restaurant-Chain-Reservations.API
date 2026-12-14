using Microsoft.Extensions.Time.Testing;
using Reservations.Domain.Common;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>
/// Closing an order (it becomes Closed, records closed-at and completes the reservation), and rule 9:
/// every method that changes an order fails once it is Closed.
/// </summary>
public class OrderCloseTests
{
    private const int RestaurantId = 1; // the restaurant of ReservationTestData.Table()

    public sealed record Visit(Order Order, Reservation Reservation, FakeTimeProvider Clock);

    /// <summary>An empty Open order for a Confirmed reservation at 19:00 tomorrow, opened at 12:00 that day.</summary>
    private static Visit OpenOrder()
    {
        var clock = Clock();
        var reservation = Book(Tomorrow(19), clock: clock).WithId(42);
        reservation.Confirm(clock);
        clock.SetUtcNow(clock.GetUtcNow().AddDays(1));
        var order = Order.Create(reservation, AlwaysOpen(), Waiter(7), completedVisits: 0, clock);
        return new Visit(order, reservation, clock);
    }

    private static Employee Waiter(int id, int restaurantId = RestaurantId,
        EmployeePosition position = EmployeePosition.Waiter) =>
        Employee.Create($"Employee {id}", restaurantId, position).WithId(id);

    private static MenuItem Dish(int id, decimal price) =>
        MenuItem.Create(RestaurantId, $"Dish {id}", "Mains", price, isAvailable: true).WithId(id);

    /// <summary>An order with one line (id 11, 2 × 100.00) that has been closed at 21:00 on the visit day.</summary>
    private static Visit ClosedOrder()
    {
        var visit = OpenOrder();
        visit.Order.AddItem(Dish(1, 100m), 2).WithId(11);
        visit.Clock.SetUtcNow(visit.Clock.GetUtcNow().AddHours(9));
        visit.Order.Close(visit.Reservation, visit.Clock);
        return visit;
    }

    [Fact]
    public void Close_SetsClosedAndClosedAt_AndCompletesTheReservation()
    {
        var (order, reservation, clock) = OpenOrder();
        order.AddItem(Dish(1, 100m), 2);
        clock.SetUtcNow(clock.GetUtcNow().AddHours(9)); // 21:00 Kyiv on the visit day

        order.Close(reservation, clock);

        Assert.Equal(OrderStatus.Closed, order.Status);
        Assert.Equal(ChainTime.Now(clock), order.ClosedAt);
        Assert.Equal(ReservationStatus.Completed, reservation.Status);
        Assert.Equal(200m, order.Total);
    }

    [Fact]
    public void Close_EmptyOrder_IsRejectedAndChangesNothing()
    {
        var (order, reservation, clock) = OpenOrder();

        var ex = Assert.Throws<BusinessRuleException>(() => order.Close(reservation, clock));

        Assert.Contains("no dishes", ex.Message);
        Assert.Equal(OrderStatus.Open, order.Status);
        Assert.Null(order.ClosedAt);
        Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
    }

    [Fact]
    public void Close_ReservationNoLongerConfirmed_IsRejectedAndLeavesTheOrderOpen()
    {
        var (order, reservation, clock) = OpenOrder();
        order.AddItem(Dish(1, 100m), 1);
        reservation.WithStatus(ReservationStatus.Completed);

        Assert.Throws<BusinessRuleException>(() => order.Close(reservation, clock));

        Assert.Equal(OrderStatus.Open, order.Status);
        Assert.Null(order.ClosedAt);
    }

    [Fact]
    public void Close_WithAnotherReservation_Throws()
    {
        var (order, _, clock) = OpenOrder();
        order.AddItem(Dish(1, 100m), 1);
        var other = Book(Tomorrow(12), clock: Clock()).WithId(43).WithStatus(ReservationStatus.Confirmed);

        Assert.Throws<ArgumentException>(() => order.Close(other, clock));
        Assert.Equal(ReservationStatus.Confirmed, other.Status);
    }

    [Fact]
    public void ChangeWaiter_ToAnotherWaiterOfTheRestaurant_IsAllowed()
    {
        var (order, _, _) = OpenOrder();

        order.ChangeWaiter(Waiter(8));

        Assert.Equal(8, order.WaiterId);
    }

    [Fact]
    public void ChangeWaiter_ToAManagerOrAWaiterOfAnotherRestaurant_IsRejected()
    {
        var (order, _, _) = OpenOrder();

        Assert.Throws<BusinessRuleException>(() => order.ChangeWaiter(Waiter(8, position: EmployeePosition.Manager)));
        Assert.Throws<BusinessRuleException>(() => order.ChangeWaiter(Waiter(9, restaurantId: 2)));
        Assert.Equal(7, order.WaiterId);
    }

    [Fact]
    public void Delete_OpenOrder_FreesTheReservationForANewOrder()
    {
        var (order, reservation, clock) = OpenOrder();

        order.Delete(reservation);

        Assert.False(reservation.HasOrder);
        Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
        var again = Order.Create(reservation, AlwaysOpen(), Waiter(8), completedVisits: 0, clock);
        Assert.Equal(OrderStatus.Open, again.Status);
    }

    [Fact]
    public void Close_CompletesTheReservation_ThatCanNoLongerBeCompletedByHand()
    {
        var visit = ClosedOrder();

        Assert.True(visit.Reservation.HasOrder);
        Assert.Throws<BusinessRuleException>(() => visit.Reservation.Complete());
    }

    [Fact]
    public void DeleteOrClose_WithAnotherReservation_IsRejected()
    {
        var (order, _, clock) = OpenOrder();
        var other = Book(Tomorrow(19), clock: Clock()).WithId(43);

        Assert.Throws<ArgumentException>(() => order.Delete(other));
        Assert.Throws<ArgumentException>(() => order.Close(other, clock));
        Assert.False(other.HasOrder);
    }

    // Rule 9: every mutating method fails on a Closed order and leaves it unchanged.

    public static TheoryData<string, Action<Visit>> Mutations => new()
    {
        { "add a new dish", v => v.Order.AddItem(Dish(2, 50m), 1) },
        { "add the same dish again", v => v.Order.AddItem(Dish(1, 100m), 1) },
        { "change a line's quantity", v => v.Order.ChangeItemQuantity(11, 5) },
        { "remove a line", v => v.Order.RemoveItem(11) },
        { "change the waiter", v => v.Order.ChangeWaiter(Waiter(8)) },
        { "delete the order", v => v.Order.Delete(v.Reservation) },
        { "close it again", v => v.Order.Close(v.Reservation, v.Clock) },
    };

    [Theory]
    [MemberData(nameof(Mutations))]
    public void ClosedOrder_RejectsEveryChange(string change, Action<Visit> mutate)
    {
        var visit = ClosedOrder();
        var closedAt = visit.Order.ClosedAt;

        var ex = Assert.Throws<BusinessRuleException>(() => mutate(visit));

        Assert.Contains("Closed", ex.Message);
        Assert.True(visit.Order.Status == OrderStatus.Closed, $"The order reopened after trying to {change}.");
        Assert.Equal(closedAt, visit.Order.ClosedAt);
        Assert.Equal(7, visit.Order.WaiterId);
        var line = Assert.Single(visit.Order.Items);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(200m, visit.Order.Total);
    }
}

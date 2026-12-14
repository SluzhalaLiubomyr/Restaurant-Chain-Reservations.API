using Microsoft.Extensions.Time.Testing;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>
/// Once an order is open, the reservation is settled through the order: it can't be edited, cancelled, marked as
/// a no-show or completed by hand, and it can't get a second order. Deleting the open order lifts all of that.
/// </summary>
public class ReservationWithOrderTests
{
    public enum Action { Edit, Cancel, NoShow, Complete, OpenAnotherOrder }

    public static TheoryData<Action> Actions() => new(Enum.GetValues<Action>());

    /// <summary>
    /// A Confirmed reservation tomorrow at 19:00 with an open order, and a clock at 12:00 that day: before the
    /// start, so cancel and edit would otherwise be allowed.
    /// </summary>
    private static (Reservation Reservation, Order Order, FakeTimeProvider Clock) WithOpenOrder()
    {
        var clock = Clock();
        var reservation = Book(Tomorrow(19), clock: clock).WithId(42);
        reservation.Confirm(clock);
        clock.SetUtcNow(clock.GetUtcNow().AddDays(1));
        var order = Order.Create(reservation, AlwaysOpen(), Waiter(), completedVisits: 0, clock);
        return (reservation, order, clock);
    }

    private static Employee Waiter() =>
        Employee.Create("Olena Koval", restaurantId: 1, EmployeePosition.Waiter).WithId(7);

    private static void Apply(Action action, Reservation reservation, FakeTimeProvider clock)
    {
        switch (action)
        {
            case Action.Edit:
                reservation.Update(Table(), AlwaysOpen(), reservation.StartsAt.AddMinutes(30), reservation.Duration,
                    guestCount: 3, tableBookings: [reservation], clock);
                break;
            case Action.Cancel:
                reservation.Cancel(clock);
                break;
            case Action.NoShow:
                clock.Advance(TimeSpan.FromHours(8)); // 20:00, after the start
                reservation.MarkNoShow(clock);
                break;
            case Action.Complete:
                reservation.Complete();
                break;
            case Action.OpenAnotherOrder:
                Order.Create(reservation, AlwaysOpen(), Waiter(), completedVisits: 0, clock);
                break;
        }
    }

    [Fact]
    public void OpeningAnOrder_MarksTheReservation()
    {
        var (reservation, _, _) = WithOpenOrder();

        Assert.True(reservation.HasOrder);
        Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
    }

    [Fact]
    public void ANewReservation_HasNoOrder()
    {
        Assert.False(Book(Tomorrow(19)).HasOrder);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public void WithAnOpenOrder_IsRefused(Action action)
    {
        var (reservation, _, clock) = WithOpenOrder();
        var startsAt = reservation.StartsAt;

        var ex = Assert.Throws<BusinessRuleException>(() => Apply(action, reservation, clock));

        Assert.Contains("already has an order", ex.Message);
        Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
        Assert.Equal(startsAt, reservation.StartsAt);
        Assert.Equal(2, reservation.GuestCount);
        Assert.True(reservation.HasOrder);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public void AfterTheOrderIsDeleted_IsAllowedAgain(Action action)
    {
        var (reservation, order, clock) = WithOpenOrder();
        order.Delete(reservation);

        Apply(action, reservation, clock);
    }
}

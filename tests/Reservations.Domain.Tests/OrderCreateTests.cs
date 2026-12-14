using Microsoft.Extensions.Time.Testing;
using Reservations.Domain.Common;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>
/// Rule 6: an order needs a Confirmed reservation, on the reservation's day, served by a waiter of its restaurant.
/// Rule 10: 5 or more completed visits at the same restaurant give a 10% discount, fixed when the order is opened.
/// </summary>
public class OrderCreateTests
{
    private const int RestaurantId = 1; // the restaurant of ReservationTestData.Table()

    /// <summary>A Confirmed reservation tomorrow at 19:00, and a clock moved to tomorrow at <paramref name="nowHour"/>.</summary>
    private static (Reservation Reservation, FakeTimeProvider Clock) ConfirmedVisitToday(int nowHour = 18)
    {
        var clock = Clock();
        var reservation = Book(Tomorrow(19), clock: clock).WithId(42);
        reservation.Confirm(clock);
        clock.SetUtcNow(clock.GetUtcNow().AddDays(1).AddHours(nowHour - 12)); // the clock starts at 12:00
        return (reservation, clock);
    }

    private static Employee Waiter(int restaurantId = RestaurantId) =>
        Employee.Create("Olena Koval", restaurantId, EmployeePosition.Waiter).WithId(7);

    [Fact]
    public void Create_ConfirmedReservationOnItsDay_OpensAnEmptyOrder()
    {
        var (reservation, clock) = ConfirmedVisitToday();

        var order = Order.Create(reservation, AlwaysOpen(), Waiter(), completedVisits: 0, clock);

        Assert.Equal(OrderStatus.Open, order.Status);
        Assert.Equal(42, order.ReservationId);
        Assert.Equal(RestaurantId, order.RestaurantId);
        Assert.Equal(7, order.WaiterId);
        Assert.Equal(ChainTime.Now(clock), order.CreatedAt); // the fake clock has no sub-microsecond part
        Assert.Null(order.ClosedAt);
        Assert.Empty(order.Items);
        Assert.Equal(0m, order.Subtotal);
        Assert.Equal(0m, order.DiscountAmount);
        Assert.Equal(0m, order.Total);
    }

    [Theory]
    [InlineData(0)]  // midnight at the start of the visit day
    [InlineData(21)] // after the visit has started
    public void Create_AnyTimeOnTheVisitDay_IsAllowed(int nowHour)
    {
        var (reservation, clock) = ConfirmedVisitToday(nowHour);

        var order = Order.Create(reservation, AlwaysOpen(), Waiter(), 0, clock);

        Assert.Equal(OrderStatus.Open, order.Status);
    }

    [Fact]
    public void Create_OnThePreviousDay_IsRejected()
    {
        var (reservation, clock) = ConfirmedVisitToday(nowHour: -1); // 23:00 the day before

        var ex = Assert.Throws<BusinessRuleException>(() => Order.Create(reservation, AlwaysOpen(), Waiter(), 0, clock));
        Assert.Contains("day of the reservation", ex.Message);
    }

    [Fact]
    public void Create_OnTheNextDay_IsRejected()
    {
        var (reservation, clock) = ConfirmedVisitToday(nowHour: 24); // 00:00 the day after

        var ex = Assert.Throws<BusinessRuleException>(() => Order.Create(reservation, AlwaysOpen(), Waiter(), 0, clock));
        Assert.Contains("day of the reservation", ex.Message);
    }

    /// <summary>
    /// A restaurant open 18:00–02:00 and a Confirmed 00:30 booking on the 11th: it belongs to the evening that
    /// opens on the 10th, so its order can be opened on that opening day (until closing at 02:00 on the 11th).
    /// </summary>
    [Theory]
    [InlineData("2026-06-10T17:00", true)]  // the opening day, before opening
    [InlineData("2026-06-10T23:50", true)]  // the evening before midnight: refused when calendar days were compared
    [InlineData("2026-06-11T00:30", true)]
    [InlineData("2026-06-11T01:59", true)]
    [InlineData("2026-06-11T02:00", false)] // closed: the evening is over
    [InlineData("2026-06-11T12:00", false)]
    [InlineData("2026-06-09T23:00", false)]
    public void Create_AfterMidnightBookingAtAnOvernightRestaurant_UsesTheOpeningDay(string now, bool allowed)
    {
        var restaurant = Restaurant(18, 2);
        var reservation = Book(Tomorrow(0, 30), restaurant, duration: TimeSpan.FromHours(1)).WithId(42);
        reservation.Confirm(Clock());
        var clock = new FakeTimeProvider(new DateTimeOffset(
            DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromHours(3))); // Kyiv summer

        if (allowed)
        {
            Assert.Equal(OrderStatus.Open, Order.Create(reservation, restaurant, Waiter(), 0, clock).Status);
        }
        else
        {
            var ex = Assert.Throws<BusinessRuleException>(() => Order.Create(reservation, restaurant, Waiter(), 0, clock));
            Assert.Contains("day of the reservation (2026-06-10)", ex.Message);
        }
    }

    [Theory]
    [InlineData(ReservationStatus.Created)]
    [InlineData(ReservationStatus.Completed)]
    [InlineData(ReservationStatus.Cancelled)]
    [InlineData(ReservationStatus.NoShow)]
    public void Create_ReservationNotConfirmed_IsRejected(ReservationStatus status)
    {
        var (reservation, clock) = ConfirmedVisitToday();
        reservation.WithStatus(status);

        var ex = Assert.Throws<BusinessRuleException>(() => Order.Create(reservation, AlwaysOpen(), Waiter(), 0, clock));
        Assert.Contains(status.ToString(), ex.Message);
    }

    [Fact]
    public void Create_ByAManager_IsRejected()
    {
        var (reservation, clock) = ConfirmedVisitToday();
        var manager = Employee.Create("Ihor Bondar", RestaurantId, EmployeePosition.Manager).WithId(8);

        var ex = Assert.Throws<BusinessRuleException>(() => Order.Create(reservation, AlwaysOpen(), manager, 0, clock));
        Assert.Contains("only a waiter", ex.Message);
    }

    [Fact]
    public void Create_ByAWaiterOfAnotherRestaurant_IsRejected()
    {
        var (reservation, clock) = ConfirmedVisitToday();

        var ex = Assert.Throws<BusinessRuleException>(
            () => Order.Create(reservation, AlwaysOpen(), Waiter(restaurantId: 2), 0, clock));
        Assert.Contains("restaurant", ex.Message);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 0)]
    [InlineData(5, 10)]
    [InlineData(12, 10)]
    public void Create_DiscountDependsOnCompletedVisits(int completedVisits, int expectedPercent)
    {
        var (reservation, clock) = ConfirmedVisitToday();

        var order = Order.Create(reservation, AlwaysOpen(), Waiter(), completedVisits, clock);

        Assert.Equal(expectedPercent, order.DiscountPercent);
    }

    [Fact]
    public void LoyaltyVisits_CountOnlyTheCustomersVisitsAtTheSameRestaurantCompletedByClosingAnOrder()
    {
        var clock = Clock();
        var here = Table();
        var elsewhere = Entities.Table.Create(restaurantId: 2, number: 1, seats: 4);
        Reservation Visit(Table table, int day, ReservationStatus status, bool hasOrder = true) =>
            Book(Tomorrow(12).AddDays(day), table: table, clock: clock).WithStatus(status).WithHasOrder(hasOrder);

        var history = new List<Reservation>();
        for (var day = 0; day < 4; day++)
            history.Add(Visit(here, day, ReservationStatus.Completed));      // 4 paid visits here
        for (var day = 4; day < 7; day++)
            history.Add(Visit(here, day, ReservationStatus.Completed, hasOrder: false)); // completed by hand
        for (var day = 0; day < 3; day++)
            history.Add(Visit(elsewhere, day, ReservationStatus.Completed)); // visits at another restaurant
        history.Add(Visit(here, 10, ReservationStatus.Cancelled, hasOrder: false));
        history.Add(Visit(here, 11, ReservationStatus.NoShow, hasOrder: false));
        history.Add(Visit(here, 12, ReservationStatus.Confirmed));          // its order is still open
        var otherCustomer = Reservation.Create(
            customerId: 2, here, AlwaysOpen(), Tomorrow(12).AddDays(13), ReservationRules.DefaultDuration,
            2, [], clock).WithStatus(ReservationStatus.Completed).WithHasOrder();
        history.Add(otherCustomer);

        var count = history.AsQueryable().Count(OrderRules.LoyaltyVisitsOf(customerId: 1, restaurantId: RestaurantId));

        Assert.Equal(4, count);
        Assert.Equal(0m, OrderRules.DiscountPercentFor(count));
    }
}

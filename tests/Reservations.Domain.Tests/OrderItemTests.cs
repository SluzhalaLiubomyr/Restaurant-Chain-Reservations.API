using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Domain.Rules;
using static Reservations.Domain.Tests.ReservationTestData;

namespace Reservations.Domain.Tests;

/// <summary>
/// Rule 7: only available dishes from the order's restaurant can be added.
/// Rule 8: a line locks the menu price when the dish is added; adding the dish again merges into that line.
/// Totals are recalculated on every change and the discount is rounded to kopecks, midpoint away from zero.
/// </summary>
public class OrderItemTests
{
    private const int RestaurantId = 1; // the restaurant of ReservationTestData.Table()

    /// <summary>An empty Open order for a Confirmed reservation, opened on the day of the visit.</summary>
    private static Order OpenOrder(int completedVisits = 0)
    {
        var clock = Clock();
        var reservation = Book(Tomorrow(19), clock: clock).WithId(42);
        reservation.Confirm(clock);
        clock.SetUtcNow(clock.GetUtcNow().AddDays(1)); // tomorrow at 12:00, the visit day
        var waiter = Employee.Create("Olena Koval", RestaurantId, EmployeePosition.Waiter).WithId(7);
        return Order.Create(reservation, waiter, completedVisits, clock);
    }

    private static MenuItem Dish(int id, decimal price, int restaurantId = RestaurantId, bool isAvailable = true) =>
        MenuItem.Create(restaurantId, $"Dish {id}", "Mains", price, isAvailable).WithId(id);

    [Fact]
    public void AddItem_NewDish_AddsALineAtTheMenuPrice()
    {
        var order = OpenOrder();

        var line = order.AddItem(Dish(1, 120.50m), 2);

        Assert.Single(order.Items);
        Assert.Equal(1, line.MenuItemId);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(120.50m, line.UnitPrice);
        Assert.Equal(241.00m, line.LineTotal);
        Assert.Equal(241.00m, order.Subtotal);
        Assert.Equal(241.00m, order.Total);
    }

    [Fact]
    public void Totals_FollowEveryAddChangeAndRemove()
    {
        var order = OpenOrder();
        order.AddItem(Dish(1, 100.00m), 1).WithId(11);
        order.AddItem(Dish(2, 45.50m), 2).WithId(12);
        Assert.Equal(191.00m, order.Total);

        order.ChangeItemQuantity(11, 3);
        Assert.Equal(391.00m, order.Subtotal);

        order.RemoveItem(12);
        Assert.Equal(300.00m, order.Subtotal);
        Assert.Equal(300.00m, order.Total);

        order.RemoveItem(11);
        Assert.Empty(order.Items);
        Assert.Equal(0m, order.Total);
    }

    // Rule 7

    [Fact]
    public void AddItem_UnavailableDish_IsRejected()
    {
        var order = OpenOrder();

        var ex = Assert.Throws<BusinessRuleException>(() => order.AddItem(Dish(1, 100m, isAvailable: false), 1));
        Assert.Contains("unavailable", ex.Message);
        Assert.Empty(order.Items);
    }

    [Fact]
    public void AddItem_DishFromAnotherRestaurant_IsRejected()
    {
        var order = OpenOrder();

        var ex = Assert.Throws<BusinessRuleException>(() => order.AddItem(Dish(1, 100m, restaurantId: 2), 1));
        Assert.Contains("restaurant 2", ex.Message);
        Assert.Empty(order.Items);
    }

    [Fact]
    public void AddItem_AgainAfterTheDishBecameUnavailable_IsRejected()
    {
        var order = OpenOrder();
        var dish = Dish(1, 100m);
        order.AddItem(dish, 1);
        dish.SetAvailability(false);

        Assert.Throws<BusinessRuleException>(() => order.AddItem(dish, 1));
        Assert.Equal(1, order.Items.Single().Quantity);
    }

    // Rule 8

    [Fact]
    public void MenuPriceChange_AfterAdding_LeavesTheOrderUnchanged()
    {
        var order = OpenOrder();
        var dish = Dish(1, 100.00m);
        order.AddItem(dish, 2);

        dish.ChangePrice(150.00m);

        Assert.Equal(100.00m, order.Items.Single().UnitPrice);
        Assert.Equal(200.00m, order.Total);
    }

    [Fact]
    public void AddItem_SameDishAgainAfterAPriceChange_MergesIntoOneLineAtTheLockedPrice()
    {
        var order = OpenOrder();
        var dish = Dish(1, 100.00m);
        var first = order.AddItem(dish, 2);
        dish.ChangePrice(150.00m);

        var merged = order.AddItem(dish, 3);

        Assert.Same(first, merged);
        var line = Assert.Single(order.Items);
        Assert.Equal(5, line.Quantity);
        Assert.Equal(100.00m, line.UnitPrice);
        Assert.Equal(500.00m, order.Total);
    }

    [Fact]
    public void ChangeItemQuantity_KeepsTheLockedPrice()
    {
        var order = OpenOrder();
        var dish = Dish(1, 100.00m);
        order.AddItem(dish, 1).WithId(11);
        dish.ChangePrice(80.00m);

        order.ChangeItemQuantity(11, 4);

        Assert.Equal(100.00m, order.Items.Single().UnitPrice);
        Assert.Equal(400.00m, order.Total);
    }

    // Quantities

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(OrderRules.MaxQuantity + 1)]
    public void AddItem_QuantityOutOfRange_IsRejected(int quantity)
    {
        var order = OpenOrder();

        Assert.Throws<BusinessRuleException>(() => order.AddItem(Dish(1, 100m), quantity));
        Assert.Empty(order.Items);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void ChangeItemQuantity_ZeroOrLess_IsRejected(int quantity)
    {
        var order = OpenOrder();
        order.AddItem(Dish(1, 100m), 2).WithId(11);

        Assert.Throws<BusinessRuleException>(() => order.ChangeItemQuantity(11, quantity));
        Assert.Equal(2, order.Items.Single().Quantity);
    }

    [Fact]
    public void AddItem_MergeBeyondTheMaximum_IsRejected()
    {
        var order = OpenOrder();
        var dish = Dish(1, 1m);
        order.AddItem(dish, OrderRules.MaxQuantity);

        Assert.Throws<BusinessRuleException>(() => order.AddItem(dish, 1));
        Assert.Equal(OrderRules.MaxQuantity, order.Items.Single().Quantity);
    }

    [Fact]
    public void ChangeOrRemove_UnknownLine_ThrowsNotFound()
    {
        var order = OpenOrder();
        order.AddItem(Dish(1, 100m), 1).WithId(11);

        Assert.Throws<NotFoundException>(() => order.ChangeItemQuantity(99, 1));
        Assert.Throws<NotFoundException>(() => order.RemoveItem(99));
    }

    // Rounding

    [Theory]
    [InlineData("12.25", "1.23", "11.02")] // 1.225 rounds up, not to the even 1.22
    [InlineData("0.05", "0.01", "0.04")]   // 0.005 rounds up, not to 0.00
    [InlineData("100.00", "10.00", "90.00")]
    public void Discount_IsRoundedToKopecksAwayFromZero(string price, string discount, string total)
    {
        var order = OpenOrder(completedVisits: OrderRules.LoyaltyVisitThreshold);

        order.AddItem(Dish(1, decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)), 1);

        Assert.Equal(decimal.Parse(discount, System.Globalization.CultureInfo.InvariantCulture), order.DiscountAmount);
        Assert.Equal(decimal.Parse(total, System.Globalization.CultureInfo.InvariantCulture), order.Total);
    }

    // Rule 9 (a closed order cannot change); closing itself arrives in phase 10.

    [Fact]
    public void LineChanges_OnAClosedOrder_AreRejected()
    {
        var order = OpenOrder();
        order.AddItem(Dish(1, 100m), 1).WithId(11);
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, OrderStatus.Closed);

        Assert.Throws<BusinessRuleException>(() => order.AddItem(Dish(2, 50m), 1));
        Assert.Throws<BusinessRuleException>(() => order.ChangeItemQuantity(11, 2));
        Assert.Throws<BusinessRuleException>(() => order.RemoveItem(11));
        Assert.Equal(100m, order.Total);
    }
}

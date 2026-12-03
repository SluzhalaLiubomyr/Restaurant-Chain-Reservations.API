using Reservations.Domain.Common;
using Reservations.Domain.Exceptions;

namespace Reservations.Domain.Entities;

/// <summary>
/// A dish or drink on a restaurant's menu. <see cref="Price"/> is in UAH with two decimals.
/// An unavailable item stays on the menu but cannot be added to new orders.
/// A menu item never moves to another restaurant.
/// </summary>
public class MenuItem
{
    public const int NameMaxLength = 200;
    public const int CategoryMaxLength = 100;

    /// <summary>Largest price that fits the numeric(12,2) column.</summary>
    public const decimal MaxPrice = 9_999_999_999.99m;

    public int Id { get; private set; }
    public int RestaurantId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Category { get; private set; } = null!;
    public decimal Price { get; private set; }
    public bool IsAvailable { get; private set; }

    private MenuItem() { } // EF Core

    public static MenuItem Create(int restaurantId, string name, string category, decimal price, bool isAvailable = true)
    {
        var item = new MenuItem { RestaurantId = Guard.Id(restaurantId, nameof(RestaurantId)) };
        item.Update(name, category, price, isAvailable);
        return item;
    }

    public void Update(string name, string category, decimal price, bool isAvailable)
    {
        Name = Guard.Text(name, nameof(Name), NameMaxLength);
        Category = Guard.Text(category, nameof(Category), CategoryMaxLength);
        Price = ValidatePrice(price);
        IsAvailable = isAvailable;
    }

    /// <summary>Changes only the price; orders keep the price they locked in when the dish was added.</summary>
    public void ChangePrice(decimal price) => Price = ValidatePrice(price);

    public void SetAvailability(bool isAvailable) => IsAvailable = isAvailable;

    private static decimal ValidatePrice(decimal price)
    {
        if (price <= 0 || price > MaxPrice)
            throw new BusinessRuleException($"Price must be greater than 0 and at most {MaxPrice}.");
        if (decimal.Round(price, 2) != price)
            throw new BusinessRuleException("Price must have at most two decimal places (whole kopecks).");

        // Normalize the scale so 120.5 and 120.50 are the same value everywhere.
        return decimal.Round(price, 2, MidpointRounding.AwayFromZero) + 0.00m;
    }
}

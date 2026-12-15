using System.ComponentModel.DataAnnotations;
using Reservations.Domain.Entities;

namespace Reservations.Application.Contracts;

/// <summary>Body for creating or updating a menu item.</summary>
/// <param name="Name">Dish name.</param>
/// <param name="Category">Menu section, e.g. "Soups".</param>
/// <param name="Price">Price in UAH with at most two decimals, e.g. 185.50.</param>
/// <param name="IsAvailable">
/// Whether the dish can be added to orders. Defaults to true. Changing the price later
/// does not change orders that already contain the dish.
/// </param>
public sealed record MenuItemRequest(
    [Required, StringLength(MenuItem.NameMaxLength, MinimumLength = 1)] string Name,
    [Required, StringLength(MenuItem.CategoryMaxLength, MinimumLength = 1)] string Category,
    [Required, Range(typeof(decimal), "0.01", "9999999999.99")] decimal? Price,
    bool IsAvailable = true);

/// <summary>A menu item as returned by the API.</summary>
/// <param name="Id">Menu item id.</param>
/// <param name="RestaurantId">Restaurant whose menu it is on.</param>
/// <param name="Name">Dish name.</param>
/// <param name="Category">Menu section.</param>
/// <param name="Price">Price in UAH, two decimals.</param>
/// <param name="IsAvailable">Whether the dish can be added to orders.</param>
public sealed record MenuItemResponse(int Id, int RestaurantId, string Name, string Category, decimal Price, bool IsAvailable)
{
    public static MenuItemResponse From(MenuItem m) =>
        new(m.Id, m.RestaurantId, m.Name, m.Category, m.Price, m.IsAvailable);
}

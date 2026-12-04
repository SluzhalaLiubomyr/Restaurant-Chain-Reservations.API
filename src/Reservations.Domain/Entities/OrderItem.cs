namespace Reservations.Domain.Entities;

/// <summary>
/// One line of an order: a dish and its quantity. <see cref="UnitPrice"/> is copied from the menu item when the
/// dish is added (rule 8), so later menu price changes don't affect the order.
/// </summary>
public class OrderItem
{
    public int Id { get; private set; }
    public int OrderId { get; private set; }
    public int MenuItemId { get; private set; }
    public int Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    /// <summary>Quantity × locked unit price.</summary>
    public decimal LineTotal => Quantity * UnitPrice;

    private OrderItem() { } // EF Core

    /// <summary>Lines are created only by their <see cref="Order"/>, which checks the rules.</summary>
    internal OrderItem(int menuItemId, int quantity, decimal unitPrice)
    {
        MenuItemId = menuItemId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    /// <summary>Only the order changes a line, after checking the quantity. The unit price never changes.</summary>
    internal void SetQuantity(int quantity) => Quantity = quantity;
}

namespace Reservations.Infrastructure.Persistence;

/// <summary>
/// Database names of constraints the API reports by name, so a violation can be turned
/// into a readable message instead of a raw constraint name.
/// </summary>
public static class ConstraintNames
{
    public const string TablesRestaurantNumber = "ix_tables_restaurant_id_number";
    public const string CustomersPhone = "ix_customers_phone";
}

namespace Reservations.Infrastructure.Persistence;

/// <summary>
/// Database names of constraints the API reports by name, so a violation can be turned
/// into a readable message instead of a raw constraint name.
/// </summary>
public static class ConstraintNames
{
    public const string TablesRestaurantNumber = "ix_tables_restaurant_id_number";
    public const string CustomersPhone = "ix_customers_phone";
    public const string OrdersReservationId = "ix_orders_reservation_id";
    public const string OrderItemsOrderMenuItem = "ix_order_items_order_id_menu_item_id";

    /// <summary>
    /// Exclusion constraint: no two active (Created / Confirmed) reservations of one table may have
    /// overlapping [starts_at, starts_at + duration + 15 min) ranges. Not modelled in EF; created in a migration.
    /// </summary>
    public const string ReservationsNoOverlap = "ex_reservations_table_id_no_overlap";
}

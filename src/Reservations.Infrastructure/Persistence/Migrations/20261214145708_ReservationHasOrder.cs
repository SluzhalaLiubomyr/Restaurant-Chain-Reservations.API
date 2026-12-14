using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reservations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReservationHasOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "has_order",
                table: "reservations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Existing data: a reservation has an order exactly when an order row points at it.
            migrationBuilder.Sql(
                "UPDATE reservations r SET has_order = true " +
                "WHERE EXISTS (SELECT 1 FROM orders o WHERE o.reservation_id = r.id);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "has_order",
                table: "reservations");
        }
    }
}

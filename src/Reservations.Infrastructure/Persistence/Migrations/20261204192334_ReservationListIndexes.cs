using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reservations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReservationListIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_reservations_customer_id",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_restaurant_id",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_table_id",
                table: "reservations");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_customer_id_restaurant_id_status",
                table: "reservations",
                columns: new[] { "customer_id", "restaurant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_restaurant_id_starts_at",
                table: "reservations",
                columns: new[] { "restaurant_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_table_id_starts_at",
                table: "reservations",
                columns: new[] { "table_id", "starts_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_reservations_customer_id_restaurant_id_status",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_restaurant_id_starts_at",
                table: "reservations");

            migrationBuilder.DropIndex(
                name: "ix_reservations_table_id_starts_at",
                table: "reservations");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_customer_id",
                table: "reservations",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_restaurant_id",
                table: "reservations",
                column: "restaurant_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_table_id",
                table: "reservations",
                column: "table_id");
        }
    }
}

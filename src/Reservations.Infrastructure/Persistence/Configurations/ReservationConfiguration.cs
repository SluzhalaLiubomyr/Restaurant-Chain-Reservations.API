using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reservations.Domain.Entities;

namespace Reservations.Infrastructure.Persistence.Configurations;

internal sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    /// <summary>Shadow property mapped to PostgreSQL's <c>xmin</c> system column.</summary>
    private const string ConcurrencyToken = "Version";

    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.HasKey(r => r.Id);

        // Optimistic concurrency on PostgreSQL's system column xmin, which changes on every row update. Status
        // changes, edits and deletes are checked against it. Opening or deleting an order sets or clears HasOrder,
        // so the reservation row is updated in the same save as the order: a cancel racing an order being opened
        // fails with 409 instead of leaving a cancelled reservation with an open order.
        builder.Property<uint>(ConcurrencyToken)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();

        // Kyiv local wall-clock time; the duration is an interval so the database can compute the end.
        builder.Property(r => r.StartsAt).HasColumnType("timestamp without time zone");
        builder.Property(r => r.Duration).HasColumnType("interval");

        builder.HasOne<Customer>().WithMany().HasForeignKey(r => r.CustomerId);
        builder.HasOne<Table>().WithMany().HasForeignKey(r => r.TableId);
        builder.HasOne<Restaurant>().WithMany().HasForeignKey(r => r.RestaurantId);

        builder.Ignore(r => r.EndsAt);

        // List filtered by restaurant and day, ordered by start.
        builder.HasIndex(r => new { r.RestaurantId, r.StartsAt });
        // Overlap check and availability search: a table's bookings around a time.
        builder.HasIndex(r => new { r.TableId, r.StartsAt });
        // Loyalty discount: a customer's Completed visits at one restaurant (has_order is checked on the few rows found).
        builder.HasIndex(r => new { r.CustomerId, r.RestaurantId, r.Status });
    }
}

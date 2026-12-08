using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reservations.Domain.Entities;

namespace Reservations.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <summary>Shadow property mapped to PostgreSQL's <c>xmin</c> system column.</summary>
    private const string ConcurrencyToken = "Version";

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.HasKey(o => o.Id);

        // Kyiv local wall-clock time, like reservation times.
        builder.Property(o => o.CreatedAt).HasColumnType("timestamp without time zone");
        builder.Property(o => o.ClosedAt).HasColumnType("timestamp without time zone");
        // Subtotal and Total are numeric(12,2) through the decimal convention; a percentage needs less.
        builder.Property(o => o.DiscountPercent).HasPrecision(5, 2);

        // One order per reservation: the unique index is the backstop against two concurrent requests.
        builder.HasOne<Reservation>().WithOne().HasForeignKey<Order>(o => o.ReservationId);
        builder.HasIndex(o => o.ReservationId).IsUnique().HasDatabaseName(ConstraintNames.OrdersReservationId);

        builder.HasOne<Restaurant>().WithMany().HasForeignKey(o => o.RestaurantId);
        // Reports: a restaurant's closed orders in a closed-at range. Also serves the restaurant FK.
        builder.HasIndex(o => new { o.RestaurantId, o.ClosedAt });
        builder.HasOne<Employee>().WithMany().HasForeignKey(o => o.WaiterId);
        // Average check by waiter: a waiter's closed orders in a closed-at range. Also serves the waiter FK.
        builder.HasIndex(o => new { o.WaiterId, o.ClosedAt });

        // Optimistic concurrency on PostgreSQL's system column xmin, which changes on every row update. Every
        // order edit updates the order row (OrdersController marks it modified even when only lines change), so
        // of two concurrent edits the second save finds a different xmin and fails with 409.
        builder.Property<uint>(ConcurrencyToken)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();

        builder.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId);
        builder.Navigation(o => o.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(o => o.DiscountAmount);
    }
}

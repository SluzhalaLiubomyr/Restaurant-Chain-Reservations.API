using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reservations.Domain.Entities;

namespace Reservations.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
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
        builder.HasOne<Employee>().WithMany().HasForeignKey(o => o.WaiterId);

        builder.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId);
        builder.Navigation(o => o.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(o => o.DiscountAmount);
    }
}

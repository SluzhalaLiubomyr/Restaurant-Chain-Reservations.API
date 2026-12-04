using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reservations.Domain.Entities;

namespace Reservations.Infrastructure.Persistence.Configurations;

internal sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.HasKey(r => r.Id);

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
        // Loyalty discount: a customer's Completed visits at one restaurant.
        builder.HasIndex(r => new { r.CustomerId, r.RestaurantId, r.Status });
    }
}

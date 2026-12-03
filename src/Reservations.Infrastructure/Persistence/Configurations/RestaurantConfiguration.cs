using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reservations.Domain.Entities;

namespace Reservations.Infrastructure.Persistence.Configurations;

internal sealed class RestaurantConfiguration : IEntityTypeConfiguration<Restaurant>
{
    public void Configure(EntityTypeBuilder<Restaurant> builder)
    {
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Name).HasMaxLength(Restaurant.NameMaxLength).IsRequired();
        builder.Property(r => r.Address).HasMaxLength(Restaurant.AddressMaxLength).IsRequired();
        builder.Property(r => r.OpenTime).HasColumnType("time without time zone");
        builder.Property(r => r.CloseTime).HasColumnType("time without time zone");

        builder.Ignore(r => r.ClosesAfterMidnight);
        builder.Ignore(r => r.OpeningDuration);
    }
}

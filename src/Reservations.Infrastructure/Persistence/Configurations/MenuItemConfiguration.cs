using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reservations.Domain.Entities;

namespace Reservations.Infrastructure.Persistence.Configurations;

internal sealed class MenuItemConfiguration : IEntityTypeConfiguration<MenuItem>
{
    public void Configure(EntityTypeBuilder<MenuItem> builder)
    {
        builder.HasKey(m => m.Id);

        builder.Property(m => m.Name).HasMaxLength(MenuItem.NameMaxLength).IsRequired();
        builder.Property(m => m.Category).HasMaxLength(MenuItem.CategoryMaxLength).IsRequired();
        // Price is numeric(12,2) through the decimal convention in AppDbContext.

        builder.HasOne<Restaurant>().WithMany().HasForeignKey(m => m.RestaurantId);
    }
}

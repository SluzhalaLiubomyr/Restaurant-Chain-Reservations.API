using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reservations.Domain.Entities;

namespace Reservations.Infrastructure.Persistence.Configurations;

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.HasKey(i => i.Id);

        // UnitPrice is numeric(12,2) through the decimal convention.
        builder.HasOne<MenuItem>().WithMany().HasForeignKey(i => i.MenuItemId);

        builder.Ignore(i => i.LineTotal);
    }
}

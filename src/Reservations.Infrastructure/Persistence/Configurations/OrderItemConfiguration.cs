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

        // One line per dish: adding a dish again merges into its line. The unique index is the backstop
        // against two concurrent requests adding the same dish.
        builder.HasIndex(i => new { i.OrderId, i.MenuItemId }).IsUnique()
            .HasDatabaseName(ConstraintNames.OrderItemsOrderMenuItem);

        builder.Ignore(i => i.LineTotal);
    }
}

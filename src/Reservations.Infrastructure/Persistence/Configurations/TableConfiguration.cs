using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reservations.Domain.Entities;

namespace Reservations.Infrastructure.Persistence.Configurations;

internal sealed class TableConfiguration : IEntityTypeConfiguration<Table>
{
    public void Configure(EntityTypeBuilder<Table> builder)
    {
        builder.HasKey(t => t.Id);

        builder.HasOne<Restaurant>().WithMany().HasForeignKey(t => t.RestaurantId);

        // A table number is unique within its restaurant; the same number may repeat across restaurants.
        builder.HasIndex(t => new { t.RestaurantId, t.Number })
            .IsUnique()
            .HasDatabaseName(ConstraintNames.TablesRestaurantNumber);
    }
}

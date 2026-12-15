using Microsoft.EntityFrameworkCore;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.Common;

internal static class AppDbContextExtensions
{
    /// <summary>Throws <see cref="NotFoundException"/> (404) when the restaurant does not exist.</summary>
    public static async Task EnsureRestaurantExistsAsync(this AppDbContext db, int restaurantId, CancellationToken ct)
    {
        if (!await db.Restaurants.AnyAsync(r => r.Id == restaurantId, ct))
            throw new NotFoundException(nameof(Restaurant), restaurantId);
    }
}

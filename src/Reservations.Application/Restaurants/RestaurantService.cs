using Microsoft.EntityFrameworkCore;
using Reservations.Application.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.Restaurants;

/// <summary>Restaurants of the chain and their opening hours.</summary>
public sealed class RestaurantService(AppDbContext db)
{
    public async Task<IReadOnlyList<RestaurantResponse>> ListAsync(CancellationToken ct)
    {
        var restaurants = await db.Restaurants.AsNoTracking().OrderBy(r => r.Id).ToListAsync(ct);
        return restaurants.Select(RestaurantResponse.From).ToList();
    }

    public async Task<RestaurantResponse> GetAsync(int id, CancellationToken ct) =>
        RestaurantResponse.From(await FindAsync(id, ct, tracking: false));

    public async Task<RestaurantResponse> CreateAsync(RestaurantRequest request, CancellationToken ct)
    {
        var restaurant = Restaurant.Create(request.Name, request.Address, request.OpenTime!.Value, request.CloseTime!.Value);
        db.Restaurants.Add(restaurant);
        await db.SaveChangesAsync(ct);
        return RestaurantResponse.From(restaurant);
    }

    public async Task<RestaurantResponse> UpdateAsync(int id, RestaurantRequest request, CancellationToken ct)
    {
        var restaurant = await FindAsync(id, ct);
        restaurant.Update(request.Name, request.Address, request.OpenTime!.Value, request.CloseTime!.Value);
        await db.SaveChangesAsync(ct);
        return RestaurantResponse.From(restaurant);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var restaurant = await FindAsync(id, ct);
        db.Restaurants.Remove(restaurant);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Restaurant> FindAsync(int id, CancellationToken ct, bool tracking = true)
    {
        var query = tracking ? db.Restaurants : db.Restaurants.AsNoTracking();
        return await query.FirstOrDefaultAsync(r => r.Id == id, ct)
               ?? throw new NotFoundException(nameof(Restaurant), id);
    }
}

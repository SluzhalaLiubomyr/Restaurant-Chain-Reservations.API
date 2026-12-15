using Microsoft.EntityFrameworkCore;
using Reservations.Application.Common;
using Reservations.Application.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.MenuItems;

/// <summary>The menu of a restaurant.</summary>
public sealed class MenuItemService(AppDbContext db)
{
    public async Task<IReadOnlyList<MenuItemResponse>> ListAsync(int restaurantId, bool? isAvailable, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var query = db.MenuItems.AsNoTracking().Where(m => m.RestaurantId == restaurantId);
        if (isAvailable is not null)
            query = query.Where(m => m.IsAvailable == isAvailable);

        var items = await query.OrderBy(m => m.Category).ThenBy(m => m.Name).ThenBy(m => m.Id).ToListAsync(ct);
        return items.Select(MenuItemResponse.From).ToList();
    }

    public async Task<MenuItemResponse> GetAsync(int restaurantId, int id, CancellationToken ct) =>
        MenuItemResponse.From(await FindAsync(restaurantId, id, ct, tracking: false));

    public async Task<MenuItemResponse> CreateAsync(int restaurantId, MenuItemRequest request, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var item = MenuItem.Create(restaurantId, request.Name, request.Category, request.Price!.Value, request.IsAvailable);
        db.MenuItems.Add(item);
        await db.SaveChangesAsync(ct);
        return MenuItemResponse.From(item);
    }

    public async Task<MenuItemResponse> UpdateAsync(int restaurantId, int id, MenuItemRequest request, CancellationToken ct)
    {
        var item = await FindAsync(restaurantId, id, ct);
        item.Update(request.Name, request.Category, request.Price!.Value, request.IsAvailable);
        await db.SaveChangesAsync(ct);
        return MenuItemResponse.From(item);
    }

    public async Task DeleteAsync(int restaurantId, int id, CancellationToken ct)
    {
        var item = await FindAsync(restaurantId, id, ct);
        db.MenuItems.Remove(item);
        await db.SaveChangesAsync(ct);
    }

    private async Task<MenuItem> FindAsync(int restaurantId, int id, CancellationToken ct, bool tracking = true)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);
        var query = tracking ? db.MenuItems : db.MenuItems.AsNoTracking();
        return await query.FirstOrDefaultAsync(m => m.Id == id && m.RestaurantId == restaurantId, ct)
               ?? throw new NotFoundException(nameof(MenuItem), id);
    }
}

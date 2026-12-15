using Microsoft.EntityFrameworkCore;
using Reservations.Application.Common;
using Reservations.Application.Contracts;
using Reservations.Domain.Entities;
using Reservations.Domain.Exceptions;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Application.Tables;

/// <summary>Tables of a restaurant.</summary>
public sealed class TableService(AppDbContext db)
{
    public async Task<IReadOnlyList<TableResponse>> ListAsync(int restaurantId, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);
        var tables = await db.Tables.AsNoTracking()
            .Where(t => t.RestaurantId == restaurantId)
            .OrderBy(t => t.Number)
            .ToListAsync(ct);
        return tables.Select(TableResponse.From).ToList();
    }

    public async Task<TableResponse> GetAsync(int restaurantId, int id, CancellationToken ct) =>
        TableResponse.From(await FindAsync(restaurantId, id, ct, tracking: false));

    public async Task<TableResponse> CreateAsync(int restaurantId, TableRequest request, CancellationToken ct)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var table = Table.Create(restaurantId, request.Number!.Value, request.Seats!.Value);
        db.Tables.Add(table);
        await db.SaveChangesAsync(ct);
        return TableResponse.From(table);
    }

    public async Task<TableResponse> UpdateAsync(int restaurantId, int id, TableRequest request, CancellationToken ct)
    {
        var table = await FindAsync(restaurantId, id, ct);
        table.Update(request.Number!.Value, request.Seats!.Value);
        await db.SaveChangesAsync(ct);
        return TableResponse.From(table);
    }

    public async Task DeleteAsync(int restaurantId, int id, CancellationToken ct)
    {
        var table = await FindAsync(restaurantId, id, ct);
        db.Tables.Remove(table);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Table> FindAsync(int restaurantId, int id, CancellationToken ct, bool tracking = true)
    {
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);
        var query = tracking ? db.Tables : db.Tables.AsNoTracking();
        return await query.FirstOrDefaultAsync(t => t.Id == id && t.RestaurantId == restaurantId, ct)
               ?? throw new NotFoundException(nameof(Table), id);
    }
}

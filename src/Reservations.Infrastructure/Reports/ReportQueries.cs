using Microsoft.EntityFrameworkCore;
using Reservations.Domain.Common;
using Reservations.Domain.Entities;
using Reservations.Infrastructure.Persistence;

namespace Reservations.Infrastructure.Reports;

/// <summary>A restaurant's revenue over a closed-at range.</summary>
/// <param name="OrderCount">Closed orders in the range.</param>
/// <param name="Revenue">Sum of their totals after discount, UAH.</param>
public sealed record RevenueRow(int OrderCount, decimal Revenue);

/// <summary>One waiter's closed orders over a closed-at range.</summary>
public sealed record WaiterAverageCheckRow(int WaiterId, string WaiterName, int OrderCount, decimal AverageCheck);

/// <summary>A dish and the quantity sold.</summary>
public sealed record TopDishRow(int MenuItemId, string Name, int Quantity);

/// <summary>
/// Read-only owner reports. Only Closed orders count, and an order falls in the period of its closed-at time
/// (Europe/Kyiv local time). Every range is half-open: <c>[start, end)</c>.
/// </summary>
public sealed class ReportQueries(AppDbContext db)
{
    public const int TopDishesLimit = 10;

    /// <summary>Number of closed orders and the sum of their totals (after discount).</summary>
    public async Task<RevenueRow> RevenueAsync(
        int restaurantId, DateTime start, DateTime end, CancellationToken ct)
    {
        var orders = ClosedOrders(restaurantId, start, end);

        // One aggregate query; SUM over no rows is NULL, hence the nullable cast.
        var totals = await orders
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Sum = g.Sum(o => (decimal?)o.Total) })
            .FirstOrDefaultAsync(ct);

        return new RevenueRow(totals?.Count ?? 0, Money.Round(totals?.Sum ?? 0m));
    }

    /// <summary>Every waiter with closed orders in the range: order count and average total, highest average first.</summary>
    public async Task<IReadOnlyList<WaiterAverageCheckRow>> AverageCheckByWaiterAsync(
        int restaurantId, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await (
                from o in ClosedOrders(restaurantId, start, end)
                join e in db.Employees on o.WaiterId equals e.Id
                group o by new { e.Id, e.Name } into g
                select new { g.Key.Id, g.Key.Name, Count = g.Count(), Average = g.Average(o => o.Total) })
            .ToListAsync(ct);

        // AVG of numeric has many decimals: round to kopecks here, then order by the rounded value.
        return rows
            .Select(r => new WaiterAverageCheckRow(r.Id, r.Name, r.Count, Money.Round(r.Average)))
            .OrderByDescending(r => r.AverageCheck)
            .ThenBy(r => r.WaiterId)
            .ToList();
    }

    /// <summary>The <see cref="TopDishesLimit"/> dishes with the highest quantity sold, ties broken by id.</summary>
    public async Task<IReadOnlyList<TopDishRow>> TopDishesAsync(
        int restaurantId, DateTime start, DateTime end, CancellationToken ct)
    {
        var top =
            from i in db.OrderItems
            join o in ClosedOrders(restaurantId, start, end) on i.OrderId equals o.Id
            group i by i.MenuItemId into g
            select new { MenuItemId = g.Key, Quantity = g.Sum(i => i.Quantity) } into t
            orderby t.Quantity descending, t.MenuItemId
            select t;

        return await (
                from t in top.Take(TopDishesLimit)
                join m in db.MenuItems on t.MenuItemId equals m.Id
                orderby t.Quantity descending, t.MenuItemId
                select new TopDishRow(m.Id, m.Name, t.Quantity))
            .ToListAsync(ct);
    }

    private IQueryable<Order> ClosedOrders(int restaurantId, DateTime start, DateTime end) =>
        db.Orders.AsNoTracking()
            .Where(o => o.RestaurantId == restaurantId
                        && o.Status == OrderStatus.Closed
                        && o.ClosedAt >= start && o.ClosedAt < end);
}

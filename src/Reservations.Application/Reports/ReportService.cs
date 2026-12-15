using Reservations.Application.Common;
using Reservations.Application.Contracts;
using Reservations.Infrastructure.Persistence;
using Reservations.Infrastructure.Reports;

namespace Reservations.Application.Reports;

/// <summary>Owner reports, read-only. The SQL is in <see cref="ReportQueries"/>; this checks the restaurant and maps the rows.</summary>
public sealed class ReportService(AppDbContext db, ReportQueries reports)
{
    public async Task<RevenueReport> RevenueAsync(ReportPeriodQuery query, CancellationToken ct)
    {
        var restaurantId = query.RestaurantId!.Value;
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var row = await reports.RevenueAsync(restaurantId, query.FromStart(), query.ToExclusive(), ct);
        return new RevenueReport(restaurantId, query.From!.Value, query.To!.Value, row.OrderCount, row.Revenue);
    }

    public async Task<IReadOnlyList<WaiterAverageCheck>> AverageCheckByWaiterAsync(
        ReportPeriodQuery query, CancellationToken ct)
    {
        var restaurantId = query.RestaurantId!.Value;
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var rows = await reports.AverageCheckByWaiterAsync(restaurantId, query.FromStart(), query.ToExclusive(), ct);
        return rows.Select(r => new WaiterAverageCheck(r.WaiterId, r.WaiterName, r.OrderCount, r.AverageCheck)).ToList();
    }

    public async Task<IReadOnlyList<TopDish>> TopDishesAsync(ReportMonthQuery query, CancellationToken ct)
    {
        var restaurantId = query.RestaurantId!.Value;
        await db.EnsureRestaurantExistsAsync(restaurantId, ct);

        var rows = await reports.TopDishesAsync(restaurantId, query.MonthStart(), query.MonthEnd(), ct);
        return rows.Select(r => new TopDish(r.MenuItemId, r.Name, r.Quantity)).ToList();
    }
}
